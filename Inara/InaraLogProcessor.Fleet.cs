using EliteJournalReader;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Extensions;
using ODEliteTracker.Localisation;
using ODEliteTracker.Services;
using ODJournalDatabase.JournalManagement;

namespace ODEliteTracker.Inara
{
    // Sends every ship and stored module when asked to, as the history sync only has what changed in the last 28 days
    public sealed partial class InaraLogProcessor
    {
        private const int EventsPerRequest = 100;
        // Inara doesn't take events over 30 days old
        private static readonly TimeSpan OldestEventAge = TimeSpan.FromDays(28);

        private static readonly List<JournalTypeEnum> FleetEventTypes =
        [
            JournalTypeEnum.Fileheader, JournalTypeEnum.LoadGame, JournalTypeEnum.GameModeChange,
            JournalTypeEnum.Location, JournalTypeEnum.FSDJump, JournalTypeEnum.CarrierJump, JournalTypeEnum.Docked, JournalTypeEnum.Undocked,
            JournalTypeEnum.JoinACrew, JournalTypeEnum.QuitACrew, JournalTypeEnum.Embark, JournalTypeEnum.Disembark,
            JournalTypeEnum.StoredShips, JournalTypeEnum.StoredModules, JournalTypeEnum.Loadout, JournalTypeEnum.SetUserShipName,
            JournalTypeEnum.ShipyardBuy, JournalTypeEnum.ShipyardNew, JournalTypeEnum.ShipyardSwap, JournalTypeEnum.ShipyardSell,
            JournalTypeEnum.ShipyardTransfer, JournalTypeEnum.SellShipOnRebuy
        ];

        private static readonly List<JournalTypeEnum> CrewEventTypes =
        [
            JournalTypeEnum.LoadGame, JournalTypeEnum.Location, JournalTypeEnum.JoinACrew, JournalTypeEnum.QuitACrew,
            JournalTypeEnum.Embark, JournalTypeEnum.Disembark
        ];

        private sealed class OwnedShip(long id, string type)
        {
            public long Id { get; } = id;
            public string Type { get; } = type;
            public string? Name { get; set; }
            public string? Ident { get; set; }
            public long? Value { get; set; }
            public bool? IsHot { get; set; }
            public string? System { get; set; }
            public string? Station { get; set; }
            public long? MarketId { get; set; }
            public JObject? Loadout { get; set; }

            public void MoveTo(string? system, string? station, long? marketId = null)
            {
                System = system;
                Station = station;
                MarketId = marketId;
            }
        }

        // The journals of this session are only saved the next time they are read, so what they have about ships is kept here
        private readonly List<JournalEntry> _liveFleetEntries = [];
        // One upload of older events at a time, as they share the wait between requests
        private readonly SemaphoreSlim _historyUploadLock = new(1, 1);
        private CancellationTokenSource? _fleetCts;

        private void KeepFleetEntry(JournalEntry entry)
        {
            if (!FleetEventTypes.Contains(entry.EventType))
                return;

            lock (_liveFleetEntries)
                _liveFleetEntries.Add(entry);
        }

        private void ForgetFleetEntries()
        {
            lock (_liveFleetEntries)
                _liveFleetEntries.Clear();
        }

        private void CancelFleetUpload()
        {
            _fleetCts?.Cancel();
            _fleetCts = null;
        }

        /// <summary>Sends all the ships the commander has with their last loadouts, and their stored modules.</summary>
        /// <param name="showProgress">Given text for the user.</param>
        /// <returns>Text for the user on how it went.</returns>
        public async Task<string> SendFleetAsync(int commanderId, Action<string> showProgress)
        {
            if (_currentCommander is not { CanUseInara: true } commander || commander.Id != commanderId || _commanderId != commanderId || !_inaraService.IsEnabled)
                return Loc.Get("Enter and verify an Inara API Key first.");

            CancelFleetUpload();
            var cts = _fleetCts = new CancellationTokenSource();
            var ct = cts.Token;

            try
            {
                showProgress(Loc.Get("Finding your ships..."));
                var (events, shipCount, moduleCount) = await Task.Run(() => BuildFleetEventsAsync(commanderId), ct);

                if (events.Count == 0)
                    return Loc.Get("Open a shipyard in the game first, so the journal has a list of your ships.");

                showProgress(Loc.Format($"Sending to Inara. Ships: {shipCount:N0}, stored modules: {moduleCount:N0}"));

                var requests = (events.Count + EventsPerRequest - 1) / EventsPerRequest;
                var confirmed = 0;

                await _historyUploadLock.WaitAsync(ct);
                try
                {
                    // Doesn't change how far the history has been sent, as this isn't part of it
                    await Task.Run(() => _inaraService.UploadHistoricalBatchAsync(events, ct, _ => confirmed++), ct);
                }
                finally
                {
                    _historyUploadLock.Release();
                }

                return confirmed == requests
                    ? Loc.Format($"Sent to Inara. Ships: {shipCount:N0}, stored modules: {moduleCount:N0}")
                    : Loc.Get("Inara didn't take all of them. Try again later.");
            }
            catch (OperationCanceledException)
            {
                return string.Empty;
            }
            catch (Exception ex)
            {
                appLog.Error("Inara", $"Sending ships failed: {ex.Message}", ex);
                return Loc.Get("Inara didn't take all of them. Try again later.");
            }
            finally
            {
                if (_fleetCts == cts)
                    _fleetCts = null;
                cts.Dispose();
            }
        }

        internal async Task<(List<InaraEventItem> Events, int Ships, int Modules)> BuildFleetEventsAsync(int commanderId)
        {
            var events = new List<InaraEventItem>();
            var (entries, live) = await GetFleetEntriesAsync(commanderId);

            var fleet = new Dictionary<long, OwnedShip>();
            var isListed = false;
            JournalEntry? storedModules = null;
            var context = new SessionContext();

            foreach (var entry in entries)
            {
                if (entry.OriginalEvent is not { } raw)
                    continue;

                UpdateSessionContext(ref context, entry.EventType, raw);
                if (context.IsNonMainGame || context.IsCrew || !JournalUploadRules.IsLiveGameVersion(context.GameVersion))
                    continue;

                switch (entry.EventType)
                {
                    case JournalTypeEnum.StoredModules:
                        storedModules = entry;
                        break;
                    case JournalTypeEnum.StoredShips:
                        fleet = ReadStoredShips(raw, fleet, context.ShipId);
                        isListed = true;
                        break;
                    default:
                        UpdateFleet(fleet, entry.EventType, raw, context);
                        break;
                }
            }

            // Without a list from a shipyard there is no telling which ships were sold
            if (!isListed)
                return (events, 0, 0);

            FindLoadouts(commanderId, fleet, live);

            var now = DateTime.UtcNow;
            foreach (var ship in fleet.Values.OrderBy(x => x.Id))
                AddShipEvents(events, ship, ship.Id == context.ShipId, now);

            var modules = 0;
            if (storedModules?.OriginalEvent is { } rawModules)
            {
                var time = storedModules.TimeStamp.ToUniversalTime();
                EnqueueStoredModules((name, ts, data) =>
                {
                    modules = (data["items"] as JArray)?.Count ?? 0;
                    events.Add(new InaraEventItem(name, ts, data));
                }, now - time > OldestEventAge ? now : time, rawModules);
            }

            return (events, fleet.Count, modules);
        }

        /// <summary>What happened to the ships since the last list of them, and which of it is from this session.</summary>
        private async Task<(List<JournalEntry> All, List<JournalEntry> Live)> GetFleetEntriesAsync(int commanderId)
        {
            List<JournalEntry> live;
            lock (_liveFleetEntries)
                live = [.. _liveFleetEntries];

            var entries = new List<JournalEntry>();
            if (_database.GetLatestEventTime(commanderId, JournalTypeEnum.StoredShips, DateTime.MaxValue) is { } listed)
            {
                // From the start of its session, for the game version
                var start = _database.GetLatestEventTime(commanderId, JournalTypeEnum.Fileheader, listed) ?? listed;
                await _database.GetJournalsStream(commanderId, FleetEventTypes, start, entry =>
                {
                    if (entry.TimeStamp >= start)
                        entries.Add(entry);
                    return Task.CompletedTask;
                }, progress: null);
            }

            // The last list of modules can be from before the last list of ships
            if (!entries.Exists(x => x.EventType == JournalTypeEnum.StoredModules)
                && _database.GetLatestEventTime(commanderId, JournalTypeEnum.StoredModules, DateTime.MaxValue) is { } modulesListed)
            {
                await _database.GetJournalsStream(commanderId, [JournalTypeEnum.StoredModules], modulesListed, entry =>
                {
                    entries.Insert(0, entry);
                    return Task.CompletedTask;
                }, progress: null);
            }

            var saved = entries.Select(x => (x.Filename, x.Offset)).ToHashSet();
            entries.AddRange(live.Where(x => !saved.Contains((x.Filename, x.Offset))));
            return (entries, live);
        }

        private static void UpdateFleet(Dictionary<long, OwnedShip> fleet, JournalTypeEnum eventType, JObject raw, SessionContext context)
        {
            switch (eventType)
            {
                case JournalTypeEnum.LoadGame:
                case JournalTypeEnum.Loadout:
                    if (GetShip(fleet, raw["ShipID"].GetLong(), raw.Value<string>("Ship")) is { } loaded)
                    {
                        loaded.Name = raw.Value<string>("ShipName") ?? loaded.Name;
                        loaded.Ident = raw.Value<string>("ShipIdent") ?? loaded.Ident;
                    }
                    break;

                case JournalTypeEnum.SetUserShipName:
                    if (GetShip(fleet, raw["ShipID"].GetLong(), raw.Value<string>("Ship")) is { } renamed)
                    {
                        renamed.Name = raw.Value<string>("UserShipName") ?? renamed.Name;
                        renamed.Ident = raw.Value<string>("UserShipId") ?? renamed.Ident;
                    }
                    break;

                case JournalTypeEnum.ShipyardBuy:
                case JournalTypeEnum.ShipyardSwap:
                    GetShip(fleet, raw["StoreShipID"].GetLong(), raw.Value<string>("StoreOldShip"))
                        ?.MoveTo(context.System, context.Station, raw["MarketID"].GetLong());
                    Remove(fleet, raw["SellShipID"].GetLong());
                    if (eventType == JournalTypeEnum.ShipyardSwap)
                        GetShip(fleet, raw["ShipID"].GetLong(), raw.Value<string>("ShipType"));
                    break;

                case JournalTypeEnum.ShipyardNew:
                    GetShip(fleet, raw["NewShipID"].GetLong(), raw.Value<string>("ShipType"))
                        ?.MoveTo(context.System, context.Station);
                    break;

                case JournalTypeEnum.ShipyardTransfer:
                    GetShip(fleet, raw["ShipID"].GetLong(), raw.Value<string>("ShipType"))
                        ?.MoveTo(context.System, context.Station, raw["MarketID"].GetLong());
                    break;

                case JournalTypeEnum.ShipyardSell:
                case JournalTypeEnum.SellShipOnRebuy:
                    Remove(fleet, raw["SellShipID"].GetLong());
                    break;
            }

            // The ship being flown goes where the commander does
            if (context.ShipId is { } current && fleet.TryGetValue(current, out var flown))
                flown.MoveTo(context.System, context.Station);
        }

        private static void Remove(Dictionary<long, OwnedShip> fleet, long? shipId)
        {
            if (shipId is { } id)
                fleet.Remove(id);
        }

        /// <summary>The ship with this ID, added if it is new. Null if it isn't a ship, but a taxi or a suit.</summary>
        private static OwnedShip? GetShip(Dictionary<long, OwnedShip> fleet, long? shipId, string? shipType)
        {
            shipType = shipType?.ToLowerInvariant();
            if (shipId is not >= 0 || !IsPlayerShip(shipType))
                return null;

            if (!fleet.TryGetValue(shipId.Value, out var ship) || ship.Type != shipType)
                fleet[shipId.Value] = ship = new OwnedShip(shipId.Value, shipType!);

            return ship;
        }

        private static Dictionary<long, OwnedShip> ReadStoredShips(JObject raw, Dictionary<long, OwnedShip> before, long? currentShipId)
        {
            var fleet = new Dictionary<long, OwnedShip>();
            // The ship being flown isn't stored, so it isn't in the list
            if (currentShipId is { } current && before.GetValueOrDefault(current) is { } flown)
                fleet[current] = flown;

            foreach (var isHere in new[] { true, false })
            {
                foreach (var item in (raw[isHere ? "ShipsHere" : "ShipsRemote"] as JArray)?.OfType<JObject>() ?? [])
                {
                    if (GetShip(fleet, item["ShipID"].GetLong(), item.Value<string>("ShipType")) is not { } ship)
                        continue;

                    ship.Name = item.Value<string>("Name");
                    ship.Ident = before.GetValueOrDefault(ship.Id)?.Ident;
                    ship.Value = item["Value"].GetLong();
                    ship.IsHot = item["Hot"].GetBool() ?? false;

                    if (isHere)
                        ship.MoveTo(raw.Value<string>("StarSystem"), raw.Value<string>("StationName"), raw["MarketID"].GetLong());
                    else if (item["InTransit"].GetBool() != true)
                        ship.MoveTo(item.Value<string>("StarSystem"), null, item["ShipMarketID"].GetLong());
                }
            }

            return fleet;
        }

        private void FindLoadouts(int commanderId, Dictionary<long, OwnedShip> fleet, List<JournalEntry> live)
        {
            var missing = fleet.Keys.ToHashSet();

            var context = new SessionContext();
            foreach (var entry in live)
            {
                if (entry.OriginalEvent is not { } raw)
                    continue;

                UpdateSessionContext(ref context, entry.EventType, raw);
                if (entry.EventType == JournalTypeEnum.Loadout && !context.IsCrew && !context.IsNonMainGame && SetLoadout(raw))
                    missing.Remove(raw["ShipID"].GetLong() ?? -1);
            }

            if (missing.Count == 0)
                return;

            foreach (var (filename, offset, time, raw) in _database.GetLoadoutsNewestFirst(commanderId, missing))
            {
                // Ship IDs are only unique to a commander, so the ship of another they were aboard can have the same one
                if (!WasOnCrew(commanderId, filename, offset, time) && SetLoadout(raw) && missing.Remove(raw["ShipID"].GetLong() ?? -1) && missing.Count == 0)
                    break;
            }

            bool SetLoadout(JObject raw)
            {
                if (raw["ShipID"].GetLong() is not { } id || !fleet.TryGetValue(id, out var ship)
                    || !string.Equals(ship.Type, raw.Value<string>("Ship"), StringComparison.OrdinalIgnoreCase))
                    return false;

                ship.Loadout = raw;
                return true;
            }
        }

        private bool WasOnCrew(int commanderId, string filename, long offset, DateTime time)
        {
            var login = _database.GetLatestEventTime(commanderId, JournalTypeEnum.LoadGame, time) ?? time;
            var isOnCrew = false;
            string? name = null;

            foreach (var raw in _database.GetEventsBefore(commanderId, CrewEventTypes, login, time, filename, offset))
            {
                if (raw.Value<string>("event") == "LoadGame")
                    name = raw.Value<string>("Commander");
                isOnCrew = JournalUploadRules.IsOnCrew(raw, isOnCrew, name);
            }

            return isOnCrew;
        }

        private void AddShipEvents(List<InaraEventItem> events, OwnedShip ship, bool isCurrent, DateTime now)
        {
            if (ship.Loadout is null)
            {
                AddShip(new JObject { ["shipType"] = ship.Type, ["shipGameID"] = ship.Id });
                return;
            }

            // No context, as where the ship was then isn't where it is now
            EnqueueLoadout((name, _, data) =>
            {
                if (name == "setCommanderShip")
                    AddShip(data);
                else
                    events.Add(new InaraEventItem(name, now, data));
            }, now, ship.Loadout, default);

            void AddShip(JObject data)
            {
                data["isCurrentShip"] = isCurrent;
                if (!string.IsNullOrEmpty(ship.Name)) data["shipName"] = ship.Name;
                if (!string.IsNullOrEmpty(ship.Ident)) data["shipIdent"] = ship.Ident;
                if (ship.IsHot is { } isHot) data["isHot"] = isHot;
                if (data["shipHullValue"] is null && ship.Value is { } value) data["shipHullValue"] = value;
                if (!string.IsNullOrEmpty(ship.System)) data["starsystemName"] = ship.System;
                if (!string.IsNullOrEmpty(ship.Station)) data["stationName"] = ship.Station;
                if (ship.MarketId is { } marketId) data["marketID"] = marketId;
                events.Add(new InaraEventItem("setCommanderShip", now, data));
            }
        }
    }
}
