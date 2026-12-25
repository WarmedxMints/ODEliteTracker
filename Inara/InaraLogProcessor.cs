using EliteJournalReader;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Database;
using ODEliteTracker.Extensions;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using System.IO;

namespace ODEliteTracker.Inara
{
    public sealed partial class InaraLogProcessor : LogProcessorBase, IAsyncDisposable
    {
        private struct SessionContext
        {
            public string? System;
            public string? Station;
            public string? ShipType;
            public long? ShipId;
            public string? GameVersion;
            public string? CommanderName;
            public bool IsCrew;
            public bool IsNonMainGame;
            public bool IsTaxiShuttle { get; set; }
            public bool IsTaxiDropship { get; set; }
            public Dictionary<string, int>? KnownRanks;
        }

        private readonly IManageJournalEvents journalManager;
        private readonly InaraApiService _inaraService;
        private readonly ODEliteTrackerDatabaseProvider _database;
        private readonly AppLogService appLog;
        private readonly TimeSpan _eventAgeLimit = TimeSpan.FromMinutes(5);
        private volatile bool _isHistorySyncRunning;
        private JournalCommander? _currentCommander;
        private CancellationTokenSource? _historySyncCts;
        private int _activeHistoryCmdrId;
        private int _commanderId;
        private SessionContext _liveContext;
        private static readonly HashSet<string> SnapshotEventNames = new(StringComparer.Ordinal)
        {
            "setCommanderCredits",
            "setCommanderRankPilot",
            "setCommanderRankEngineer",
            "setCommanderRankPower",
            "setCommanderReputationMajorFaction",
            "setCommanderReputationMinorFaction",
            "setCommanderGameStatistics",
            "setCommanderInventoryCargo",
            "setCommanderInventoryMaterials",
            "setCommanderInventory",
            "resetCommanderInventory",
            "setCommanderStorageModules",
            "setCommanderShipLoadout",
            "setCommanderSuitLoadout",
            "setCommunityGoal",
            "setCommanderCommunityGoalProgress"
        };
        public override string StoreName => "Inara";

        public override Dictionary<JournalTypeEnum, bool> EventsToParse { get; } = new()
        {
            { JournalTypeEnum.Fileheader, true },
            { JournalTypeEnum.LoadGame, true },
            { JournalTypeEnum.GameModeChange, true },
            { JournalTypeEnum.Location, true },
            { JournalTypeEnum.FSDJump, true },
            { JournalTypeEnum.CarrierJump, true },
            { JournalTypeEnum.Docked, true },
            { JournalTypeEnum.Undocked, true },
            { JournalTypeEnum.Rank, true },
            { JournalTypeEnum.Progress, true },
            { JournalTypeEnum.Reputation, true },
            { JournalTypeEnum.Materials, true },
            { JournalTypeEnum.Cargo, true },
            { JournalTypeEnum.Loadout, true },
            { JournalTypeEnum.ShipLocker, true },
            { JournalTypeEnum.ShipyardBuy, true },
            { JournalTypeEnum.ShipyardSwap, true },
            { JournalTypeEnum.ShipyardSell, true },
            { JournalTypeEnum.ShipyardNew, true },
            { JournalTypeEnum.MissionAccepted, true },
            { JournalTypeEnum.MissionCompleted, true },
            { JournalTypeEnum.MissionFailed, true },
            { JournalTypeEnum.MissionAbandoned, true },
            { JournalTypeEnum.CommunityGoal, true },
            { JournalTypeEnum.JoinACrew, true },
            { JournalTypeEnum.QuitACrew, true },
            { JournalTypeEnum.Embark, true },
            { JournalTypeEnum.Disembark, true },
            { JournalTypeEnum.EngineerProgress, true },
            { JournalTypeEnum.Promotion, true },
            { JournalTypeEnum.SetUserShipName, true },
            { JournalTypeEnum.ShipyardTransfer, true },
            { JournalTypeEnum.StoredShips, true },
            { JournalTypeEnum.StoredModules, true },
            { JournalTypeEnum.PVPKill, true },
            { JournalTypeEnum.Died, true },
            { JournalTypeEnum.Interdicted, true },
            { JournalTypeEnum.EscapeInterdiction, true },
            { JournalTypeEnum.Statistics, true },
            { JournalTypeEnum.Powerplay, true },
            { JournalTypeEnum.PowerplayJoin, true },
            { JournalTypeEnum.PowerplayLeave, true },
            { JournalTypeEnum.PowerplayMerits, true },
            { JournalTypeEnum.SuitLoadout, true },
            { JournalTypeEnum.CreateSuitLoadout, true },
            { JournalTypeEnum.SwitchSuitLoadout, true },
            { JournalTypeEnum.RenameSuitLoadout, true },
            { JournalTypeEnum.DeleteSuitLoadout, true },
            { JournalTypeEnum.Touchdown, true },
            { JournalTypeEnum.Interdiction, true },
            { JournalTypeEnum.MaterialCollected, true },
            { JournalTypeEnum.MaterialDiscarded, true },
            { JournalTypeEnum.MaterialTrade, true },
            { JournalTypeEnum.EngineerCraft, true },
            { JournalTypeEnum.Synthesis, true },
            { JournalTypeEnum.TechnologyBroker, true },
            { JournalTypeEnum.SellShipOnRebuy, true },
            { JournalTypeEnum.DropshipDeploy, true },
        };

        public override bool ShowLogParserActivity => false;
        public InaraLogProcessor(IManageJournalEvents journalManager, InaraApiService inaraService, IODDatabaseProvider database, AppLogService appLog)
        {
            this.journalManager = journalManager;
            _inaraService = inaraService;
            _database = (ODEliteTrackerDatabaseProvider)database;
            this.appLog = appLog;
            _inaraService.OnLiveBatchUploaded = syncedUtc =>
            {
                // While a history sync runs it owns the watermark, otherwise a failed sync would leave a gap
                if (_isHistorySyncRunning || _currentCommander is not { CanUseInara: true })
                    return;

                // Only ever move the watermark forward
                if (syncedUtc <= _currentCommander.LastInaraSyncUtc)
                    return;

                _database.UpdateCommanderInaraSync(_currentCommander.Id, syncedUtc);
                // Not a copy, the journal manager hands the same object back when switching back to this commander
                _currentCommander.LastInaraSyncUtc = syncedUtc;
            };

            journalManager.RegisterLogProcessor(this);
        }
        public override DateTime GetJournalAge(DateTime defaultAge) => DateTime.UtcNow.AddDays(-1);

        public override Task ParseHistoryStream(JournalEntry evt)
        {
            if (evt.OriginalEvent is null)
                return Task.CompletedTask;
            UpdateSessionContext(ref _liveContext, evt.EventType, evt.OriginalEvent);
            return Task.CompletedTask;
        }

        public override void ParseJournalEvent(JournalEntry evt)
        {
            // The selected commander changes before our state is reset, so ignore the new one's events until then
            if (evt.OriginalEvent is null || evt.CommanderID != _commanderId)
                return;

            var raw = evt.OriginalEvent;
            UpdateSessionContext(ref _liveContext, evt.EventType, raw);
            KeepFleetEntry(evt);

            if (_liveContext.IsNonMainGame)
                return;

            if (!IsLive || !_inaraService.IsEnabled || _liveContext.IsCrew || !JournalUploadRules.IsLiveGameVersion(_liveContext.GameVersion))
                return;

            var utcTimestamp = evt.TimeStamp.ToUniversalTime();
            if ((DateTime.UtcNow - utcTimestamp) > _eventAgeLimit)
                return;
            MapEventToSink(evt.EventType,
                           utcTimestamp,
                           raw,
                           _liveContext,
                           _inaraService.EnqueueEvent,
                           IsLive);
        }

        public override void SetStoreLiveStatus(bool v)
        {
            base.SetStoreLiveStatus(v);

            if (!v)
                return;

            var cmdr = journalManager.SelectedCommander;
            if (cmdr != null)
            {
                _currentCommander = cmdr;
                if (cmdr.CanUseInara)
                {
                    TriggerHistorySync(cmdr);
                }
            }
        }

        public override void RunBeforeParsingHistory(int currentCmdrId)
        {
            _commanderId = currentCmdrId;
            CancelOtherHistorySync(currentCmdrId);
        }

        private void CancelOtherHistorySync(int currentCmdrId)
        {
            if (_activeHistoryCmdrId != 0 && _activeHistoryCmdrId != currentCmdrId)
            {
                _historySyncCts?.Cancel();
                _historySyncCts?.Dispose();
                _historySyncCts = null;
                _activeHistoryCmdrId = 0;
            }
        }

        public override void ClearData()
        {
            _liveContext = new SessionContext
            {
                KnownRanks = new(StringComparer.OrdinalIgnoreCase)
            };
            CancelFleetUpload();
            ForgetFleetEntries();
            _inaraService.ResetState();
            _currentCommander = journalManager.SelectedCommander;
            // Stop the previous commander's sync before the account it uploads to is changed
            CancelOtherHistorySync(_currentCommander?.Id ?? 0);
            if (_currentCommander is { CanUseInara: true })
            {
                _inaraService.CommanderName = _currentCommander.EffectiveInaraCommanderName;
                _inaraService.ApiKey = _currentCommander.InaraApiKey;
                return;
            }

            _inaraService.CommanderName = string.Empty;
            _inaraService.ApiKey = string.Empty;
        }

        public override void SaveData()
        {
            if (_inaraService.PendingCount > 0)
            {
                Task.Run(() => _inaraService.FlushAsync(TimeSpan.FromSeconds(3)))
                    .GetAwaiter()
                    .GetResult();
            }
        }

        public async ValueTask DisposeAsync()
        {
            CancelFleetUpload();
            await _inaraService.FlushAsync(TimeSpan.FromSeconds(3));
            _historySyncCts?.Cancel();
            _historySyncCts?.Dispose();
            _historySyncCts = null;
            base.Dispose();
        }

        private static void UpdateSessionContext(ref SessionContext ctx, JournalTypeEnum eventType, JObject raw)
        {
            if (eventType == JournalTypeEnum.GameModeChange)
            {
                var mode = raw["GameMode"]?.Value<string>()?.ToLowerInvariant();
                ctx.IsNonMainGame = !string.IsNullOrEmpty(mode)
                    && !string.Equals(mode, "MainGame", StringComparison.OrdinalIgnoreCase);
                return;
            }

            if (ctx.IsNonMainGame)
                return;

            if (eventType == JournalTypeEnum.LoadGame)
                ctx.CommanderName = raw["Commander"]?.Value<string>();

            ctx.IsCrew = JournalUploadRules.IsOnCrew(raw, ctx.IsCrew, ctx.CommanderName);

            switch (eventType)
            {
                case JournalTypeEnum.Fileheader:
                    ctx.GameVersion = raw["gameversion"]?.Value<string>();
                    break;
                case JournalTypeEnum.Location:
                    ctx.System = raw["StarSystem"]?.Value<string>() ?? ctx.System;
                    ctx.Station = raw["Docked"].GetBool() == true
                        ? raw["StationName"]?.Value<string>()
                        : null;
                    break;
                case JournalTypeEnum.FSDJump:
                case JournalTypeEnum.CarrierJump:
                    ctx.System = raw["StarSystem"]?.Value<string>() ?? ctx.System;
                    ctx.Station = null;
                    break;
                case JournalTypeEnum.Docked:
                    ctx.System = raw["StarSystem"]?.Value<string>() ?? ctx.System;
                    ctx.Station = raw["StationName"]?.Value<string>();
                    break;
                case JournalTypeEnum.JoinACrew:
                case JournalTypeEnum.QuitACrew:
                    // A remote crew has the captain's location, ours is in the next Location event
                    ctx.System = null;
                    ctx.Station = null;
                    break;
                case JournalTypeEnum.Embark:
                    bool taxi = raw["Taxi"].GetBool() ?? false;
                    bool dropship = raw["Dropship"].GetBool() ?? false;
                    ctx.IsTaxiDropship = dropship;
                    ctx.IsTaxiShuttle = taxi && !dropship;
                    // Getting into an SRV has the SRV's ID, not the ship's
                    bool srv = raw["SRV"].GetBool() ?? false;
                    if (raw["ID"].GetLong() is long embarkShipId && embarkShipId >= 0 && !taxi && !dropship && !srv)
                        ctx.ShipId = embarkShipId;
                    break;
                case JournalTypeEnum.Disembark:
                    ctx.IsTaxiShuttle = false;
                    ctx.IsTaxiDropship = false;
                    break;
                case JournalTypeEnum.LoadGame:
                case JournalTypeEnum.Loadout:
                    // Boarding another commander's ship logs a Loadout for their ship
                    if (ctx.IsCrew)
                        break;

                    var ship = raw["Ship"]?.Value<string>()?.ToLowerInvariant();
                    if (IsPlayerShip(ship))
                    {
                        ctx.ShipType = ship;
                        ctx.ShipId = raw["ShipID"].GetLong();
                        ctx.IsTaxiShuttle = false;
                        ctx.IsTaxiDropship = false;
                    }
                    else if (!string.IsNullOrEmpty(ship) && ship.Contains("taxi", StringComparison.OrdinalIgnoreCase))
                    {
                        ctx.IsTaxiShuttle = ship.StartsWith("adder_taxi", StringComparison.OrdinalIgnoreCase);
                        ctx.IsTaxiDropship = ship.StartsWith("vulture_taxi", StringComparison.OrdinalIgnoreCase);
                    }
                    break;
                case JournalTypeEnum.ShipyardSwap:
                    {
                        if (!ctx.IsCrew)
                        {
                            var shp = raw["ShipType"]?.Value<string>()?.ToLowerInvariant();
                            if (IsPlayerShip(shp))
                            {
                                ctx.ShipType = shp;
                                ctx.ShipId = raw["ShipID"].GetLong() ?? ctx.ShipId;
                            }
                        }
                        break;
                    }
                case JournalTypeEnum.ShipyardNew:
                    {
                        if (!ctx.IsCrew)
                        {
                            var shipt = raw["ShipType"]?.Value<string>()?.ToLowerInvariant();
                            if (IsPlayerShip(shipt))
                            {
                                ctx.ShipType = shipt;
                                ctx.ShipId = raw["NewShipID"].GetLong() ?? ctx.ShipId;
                            }
                        }
                        break;
                    }
            }
        }

        private static bool IsPlayerShip(string? shipType)
        {
            if (string.IsNullOrWhiteSpace(shipType))
                return false;

            // Exclude suits, SRVs (Scarab, Scorpion, Rhino), SLFs, SLVs (Nomad), taxis, and dropships
            if (shipType.Contains("suit", StringComparison.OrdinalIgnoreCase) ||
                shipType.Contains("buggy", StringComparison.OrdinalIgnoreCase) ||
                shipType.Contains("rhino", StringComparison.OrdinalIgnoreCase) ||
                shipType.Contains("fighter", StringComparison.OrdinalIgnoreCase) ||
                shipType.Contains("nomad", StringComparison.OrdinalIgnoreCase) ||
                shipType.Contains("lander", StringComparison.OrdinalIgnoreCase) ||
                shipType.Contains("taxi", StringComparison.OrdinalIgnoreCase) ||
                shipType.StartsWith("combat_multicrew_service", StringComparison.OrdinalIgnoreCase) ||
                shipType.StartsWith("gdn_", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return true;
        }

        private void MapEventToSink(JournalTypeEnum eventType, DateTime utcTimestamp, JObject raw, SessionContext ctx, Action<string, DateTime, JObject> sink, bool isLive)
        {
            switch (eventType)
            {
                case JournalTypeEnum.LoadGame:
                    EnqueueCredits(sink, utcTimestamp, raw);
                    EnqueueShipInfo(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.Location:
                    EnqueueLocation(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.FSDJump:
                    EnqueueFsdJump(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.Docked:
                    EnqueueDocked(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.Rank:
                case JournalTypeEnum.Progress:
                    EnqueueRanks(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.Reputation:
                    EnqueueReputation(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.Materials:
                    EnqueueMaterials(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.Cargo:
                    EnqueueCargo(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.Loadout:
                    EnqueueLoadout(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.ShipLocker:
                    EnqueueShipLocker(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.ShipyardNew:
                    EnqueueShipyardNew(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.ShipyardBuy:
                    EnqueueShipyardBuy(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.ShipyardSwap:
                    EnqueueShipyardSwap(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.ShipyardSell:
                    EnqueueShipyardSell(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.MissionAccepted:
                    EnqueueMissionAccepted(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.MissionCompleted:
                    EnqueueMissionCompleted(sink, utcTimestamp, raw, isLive);
                    break;
                case JournalTypeEnum.MissionFailed:
                    EnqueueMissionStatus(sink, "setCommanderMissionFailed", utcTimestamp, raw);
                    break;
                case JournalTypeEnum.MissionAbandoned:
                    EnqueueMissionStatus(sink, "setCommanderMissionAbandoned", utcTimestamp, raw);
                    break;
                case JournalTypeEnum.CommunityGoal:
                    EnqueueCommunityGoal(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.EngineerProgress:
                    EnqueueEngineerProgress(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.Promotion:
                    EnqueuePromotion(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.SetUserShipName:
                    EnqueueSetUserShipName(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.ShipyardTransfer:
                    EnqueueShipyardTransfer(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.StoredShips:
                    EnqueueStoredShips(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.PVPKill:
                    EnqueuePvpKill(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.Died:
                    EnqueueDied(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.Interdiction:
                    EnqueueInterdiction(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.Interdicted:
                    EnqueueInterdicted(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.EscapeInterdiction:
                    EnqueueEscapeInterdiction(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.Statistics:
                    EnqueueGameStatistics(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.Powerplay:
                case JournalTypeEnum.PowerplayJoin:
                case JournalTypeEnum.PowerplayMerits:
                    EnqueuePowerplay(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.PowerplayLeave:
                    EnqueuePowerplayLeave(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.StoredModules:
                    EnqueueStoredModules(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.SuitLoadout:
                case JournalTypeEnum.CreateSuitLoadout:
                case JournalTypeEnum.SwitchSuitLoadout:
                    EnqueueSuitLoadout(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.RenameSuitLoadout:
                    EnqueueRenameSuitLoadout(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.DeleteSuitLoadout:
                    EnqueueDeleteSuitLoadout(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.CarrierJump:
                    EnqueueCarrierJump(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.Touchdown:
                    EnqueueTouchdown(sink, utcTimestamp, raw, ctx);
                    break;
                case JournalTypeEnum.MaterialCollected:
                    if (isLive)
                        EnqueueMaterialDelta(sink, "addCommanderInventoryMaterialsItem", utcTimestamp,
                            raw["Name"]?.Value<string>()?.ToLowerInvariant(), raw["Count"].GetInt() ?? 0);
                    break;
                case JournalTypeEnum.MaterialDiscarded:
                    if (isLive)
                        EnqueueMaterialDelta(sink, "delCommanderInventoryMaterialsItem", utcTimestamp,
                            raw["Name"]?.Value<string>()?.ToLowerInvariant(), raw["Count"].GetInt() ?? 0);
                    break;
                case JournalTypeEnum.MaterialTrade:
                    if (isLive)
                        EnqueueMaterialTrade(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.EngineerCraft:
                    if (isLive)
                        EnqueueMaterialListDelta(sink, "delCommanderInventoryMaterialsItem", utcTimestamp, raw["Ingredients"] as JArray);
                    break;
                case JournalTypeEnum.Synthesis:
                case JournalTypeEnum.TechnologyBroker:
                    if (isLive)
                        EnqueueMaterialListDelta(sink, "delCommanderInventoryMaterialsItem", utcTimestamp, raw["Materials"] as JArray);
                    break;
                case JournalTypeEnum.SellShipOnRebuy:
                    EnqueueSellShipOnRebuy(sink, utcTimestamp, raw);
                    break;
                case JournalTypeEnum.DropshipDeploy:
                    EnqueueTouchdown(sink, utcTimestamp, raw, ctx);
                    break;
            }
        }

        private void EnqueueSellShipOnRebuy(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            var shipType = raw["ShipType"]?.Value<string>()?.ToLowerInvariant();
            long shipId = raw["SellShipID"].GetLong() ?? -1;
            if (!IsPlayerShip(shipType) || shipId < 0)
                return;

            sink("delCommanderShip", ts, new JObject
            {
                ["shipType"] = shipType,
                ["shipGameID"] = shipId
            });
        }

        private void EnqueueCarrierJump(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            var sys = raw["StarSystem"]?.Value<string>();
            if (string.IsNullOrEmpty(sys)) return;

            var data = new JObject { ["starsystemName"] = sys };
            if (raw["StarPos"] is JArray pos && pos.Count == 3) data["starsystemCoords"] = pos;
            if (!string.IsNullOrEmpty(raw["StationName"]?.Value<string>())) data["stationName"] = raw["StationName"]!.Value<string>();
            if (raw["MarketID"].GetLong() is long id) data["marketID"] = id;

            if (!ctx.IsCrew)
            {
                if (!string.IsNullOrEmpty(ctx.ShipType)) data["shipType"] = ctx.ShipType;
                if (ctx.ShipId >= 0) data["shipGameID"] = ctx.ShipId;
            }

            sink("addCommanderTravelCarrierJump", ts, data);
            EnqueueMinorFactionReputation(sink, ts, raw);
        }

        private void EnqueueTouchdown(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            // Skip automatic ship recall touchdowns when PlayerControlled is false
            if (raw["PlayerControlled"]?.Type == JTokenType.Boolean && !raw["PlayerControlled"]!.Value<bool>())
                return;

            var sys = raw["StarSystem"]?.Value<string>() ?? ctx.System;
            if (string.IsNullOrEmpty(sys)) return;

            var data = new JObject { ["starsystemName"] = sys };
            var body = raw["Body"]?.Value<string>();
            if (!string.IsNullOrEmpty(body)) data["starsystemBodyName"] = body;

            if (raw["Latitude"].GetDouble() is double lat && raw["Longitude"].GetDouble() is double lon)
            {
                data["starsystemBodyCoords"] = new JArray
                {
                    lat,
                    lon,
                };
            }

            if (!ctx.IsCrew && !ctx.IsTaxiShuttle && !ctx.IsTaxiDropship)
            {
                if (!string.IsNullOrEmpty(ctx.ShipType)) data["shipType"] = ctx.ShipType;
                if (ctx.ShipId >= 0) data["shipGameID"] = ctx.ShipId;
            }
            AppendTaxiFlags(data, ctx);
            sink("addCommanderTravelLand", ts, data);
        }

        private void EnqueueInterdiction(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            var opponent = raw["Interdicted"]?.Value<string>()
                ?? raw["Power"]?.Value<string>()
                ?? raw["Faction"]?.Value<string>();
            if (string.IsNullOrEmpty(opponent)) return;

            var data = new JObject
            {
                ["opponentName"] = opponent,
                ["isPlayer"] = raw["IsPlayer"].GetBool() ?? false,
                ["isSuccess"] = raw["Success"].GetBool() ?? false
            };
            if (!string.IsNullOrEmpty(ctx.System)) data["starsystemName"] = ctx.System;

            sink("addCommanderCombatInterdiction", ts, data);
        }

        private void EnqueueSuitLoadout(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            long loadoutId = raw["LoadoutID"].GetLong() ?? 0;
            var suitName = raw["SuitName"]?.Value<string>();
            long suitId = raw["SuitID"].GetLong() ?? 0;
            if (loadoutId <= 0 || string.IsNullOrEmpty(suitName) || suitId <= 0)
                return;

            var data = new JObject
            {
                ["loadoutGameID"] = loadoutId,
                ["loadoutName"] = raw["LoadoutName"]?.Value<string>() ?? string.Empty,
                ["suitType"] = suitName,
                ["suitGameID"] = suitId
            };

            if (raw["SuitMods"] is JArray suitMods && suitMods.Count > 0)
                data["suitMods"] = suitMods.DeepClone();

            if (raw["Modules"] is JArray modules)
            {
                var loadout = new JArray();

                foreach (var mod in modules.OfType<JObject>())
                {
                    var slot = mod["SlotName"]?.Value<string>();
                    var item = mod["ModuleName"]?.Value<string>();
                    if (string.IsNullOrEmpty(slot) || string.IsNullOrEmpty(item))
                        continue;

                    var entry = new JObject
                    {
                        ["slotName"] = slot,
                        ["itemName"] = item,
                        ["itemGameID"] = mod["SuitModuleID"].GetLong() ?? 0
                    };

                    if (mod["Class"].GetInt() is int cls)
                        entry["itemClass"] = cls;

                    if (mod["WeaponMods"] is JArray weaponMods && weaponMods.Count > 0)
                    {
                        var engList = new JArray();
                        foreach (var wm in weaponMods)
                        {
                            var modName = wm.Value<string>();
                            if (!string.IsNullOrEmpty(modName))
                            {
                                engList.Add(new JObject { ["blueprintName"] = modName });
                            }
                        }
                        if (engList.Count > 0)
                            entry["engineering"] = engList;
                    }

                    loadout.Add(entry);
                }
                if (loadout.Count == 0)
                    return;
                data["suitLoadout"] = loadout;
            }

            sink("setCommanderSuitLoadout", ts, data);
        }

        private void EnqueueRenameSuitLoadout(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            long loadoutId = raw["LoadoutID"].GetLong() ?? 0;
            var loadoutName = raw["LoadoutName"]?.Value<string>();
            if (loadoutId <= 0 || string.IsNullOrEmpty(loadoutName))
                return;

            sink("updateCommanderSuitLoadout", ts, new JObject
            {
                ["loadoutGameID"] = loadoutId,
                ["loadoutName"] = loadoutName
            });
        }

        private void EnqueueDeleteSuitLoadout(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            long loadoutId = raw["LoadoutID"].GetLong() ?? 0;
            if (loadoutId <= 0)
                return;

            sink("delCommanderSuitLoadout", ts, new JObject
            {
                ["loadoutGameID"] = loadoutId
            });
        }

        private void EnqueueStoredModules(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            if (raw["Items"] is not JArray modules)
                return;

            var items = new JArray();
            foreach (var mod in modules.OfType<JObject>())
            {
                var name = mod["Name"]?.Value<string>();
                if (string.IsNullOrEmpty(name))
                    continue;

                var entry = new JObject
                {
                    ["itemName"] = name,
                    ["itemValue"] = mod["BuyPrice"].GetLong() ?? 0,
                    ["isHot"] = mod["Hot"].GetBool() ?? false
                };

                if (mod["InTransit"].GetBool() != true)
                {
                    var sys = mod["StarSystem"]?.Value<string>();
                    if (!string.IsNullOrEmpty(sys)) entry["starsystemName"] = sys;
                    if (mod["MarketID"].GetLong() is long id) entry["marketID"] = id;
                }

                if (mod["EngineerModifications"]?.Value<string>() is string emods)
                {
                    var engObj = new JObject
                    {
                        ["blueprintName"] = emods
                    };
                    if (mod["Level"].GetInt() is int level) engObj["blueprintLevel"] = level;
                    if (mod["Quality"].GetDouble() is double qaulity) engObj["blueprintQuality"] = qaulity;
                    entry["engineering"] = engObj;
                }

                items.Add(entry);
            }

            sink("setCommanderStorageModules", ts, new JObject { ["items"] = items });
        }

        private void EnqueuePowerplay(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            var power = raw["Power"]?.Value<string>();
            if (string.IsNullOrEmpty(power))
                return;

            var data = new JObject
            {
                ["powerName"] = power,
                ["rankValue"] = raw["Rank"].GetInt() ?? 0
            };

            // Powerplay login event uses "Merits"; PowerplayMerits uses "TotalMerits"
            if (raw["TotalMerits"].GetInt() is int totalMerits)
                data["meritsValue"] = totalMerits;
            else if (raw["Merits"].GetInt() is int merits)
                data["meritsValue"] = merits;

            sink("setCommanderRankPower", ts, data);
        }

        private void EnqueuePowerplayLeave(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            var power = raw["Power"]?.Value<string>();
            if (string.IsNullOrEmpty(power))
                return;

            sink("setCommanderRankPower", ts, new JObject
            {
                ["powerName"] = power,
                ["rankValue"] = -1
            });
        }

        private void EnqueueGameStatistics(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            var stats = (JObject)raw.DeepClone();
            stats.Remove("timestamp");
            stats.Remove("event");

            if (stats.Count > 0)
                sink("setCommanderGameStatistics", ts, stats);
        }

        private void EnqueuePvpKill(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            var victim = raw["Victim"]?.Value<string>();
            if (string.IsNullOrEmpty(victim)) return;

            var data = new JObject { ["opponentName"] = victim };
            if (!string.IsNullOrEmpty(ctx.System)) data["starsystemName"] = ctx.System;
            sink("addCommanderCombatKill", ts, data);
        }

        private void EnqueueDied(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            var data = new JObject();
            if (!string.IsNullOrEmpty(ctx.System)) data["starsystemName"] = ctx.System;

            // Solo killer ("KillerName") or wing killers ("Killers" array)
            var killerName = raw["KillerName"]?.Value<string>();
            if (!string.IsNullOrEmpty(killerName))
            {
                data["opponentName"] = killerName;
            }
            else if (raw["Killers"] is JArray killers && killers.Count > 0)
            {
                var names = killers.OfType<JObject>()
                    .Select(k => k["Name"]?.Value<string>())
                    .Where(n => !string.IsNullOrEmpty(n));
                data["wingOpponentNames"] = new JArray(names);
            }

            sink("addCommanderCombatDeath", ts, data);
        }

        private void EnqueueInterdicted(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            var interdictor = raw["Interdictor"]?.Value<string>()
                    ?? raw["Power"]?.Value<string>()
                    ?? raw["Faction"]?.Value<string>();
            if (string.IsNullOrEmpty(interdictor)) return;

            var data = new JObject
            {
                ["opponentName"] = interdictor,
                ["isPlayer"] = raw["IsPlayer"].GetBool() ?? false,
                ["isSubmit"] = raw["Submitted"].GetBool() ?? false
            };
            if (!string.IsNullOrEmpty(ctx.System)) data["starsystemName"] = ctx.System;
            sink("addCommanderCombatInterdicted", ts, data);
        }

        private void EnqueueEscapeInterdiction(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            var interdictor = raw["Interdictor"]?.Value<string>();
            if (string.IsNullOrEmpty(interdictor)) return;

            var data = new JObject
            {
                ["opponentName"] = interdictor,
                ["isPlayer"] = raw["IsPlayer"].GetBool() ?? false
            };
            if (!string.IsNullOrEmpty(ctx.System)) data["starsystemName"] = ctx.System;
            sink("addCommanderCombatInterdictionEscape", ts, data);
        }

        private void EnqueueStoredShips(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            if (ctx.IsCrew) return;

            // Ships parked at the current station
            if (raw["ShipsHere"] is JArray shipsHere)
            {
                foreach (var s in shipsHere.OfType<JObject>())
                {
                    var shipType = s["ShipType"]?.Value<string>()?.ToLowerInvariant();
                    long shipId = s["ShipID"].GetLong() ?? -1;
                    if (!IsPlayerShip(shipType) || shipId < 0) continue;

                    var data = new JObject
                    {
                        ["shipType"] = shipType,
                        ["shipGameID"] = shipId,
                        ["isCurrentShip"] = false
                    };
                    if (!string.IsNullOrEmpty(s["Name"]?.Value<string>())) data["shipName"] = s["Name"]!.Value<string>();
                    if (s["Value"].GetLong() is long value) data["shipHullValue"] = value;
                    if (!string.IsNullOrEmpty(ctx.System)) data["starsystemName"] = ctx.System;
                    if (!string.IsNullOrEmpty(ctx.Station)) data["stationName"] = ctx.Station;

                    sink("setCommanderShip", ts, data);
                }
            }

            // Ships parked at remote stations (or currently in transit)
            if (raw["ShipsRemote"] is JArray shipsRemote)
            {
                foreach (var s in shipsRemote.OfType<JObject>())
                {
                    var shipType = s["ShipType"]?.Value<string>()?.ToLowerInvariant();
                    long shipId = s["ShipID"].GetLong() ?? -1;
                    if (!IsPlayerShip(shipType) || shipId < 0) continue;

                    var data = new JObject
                    {
                        ["shipType"] = shipType,
                        ["shipGameID"] = shipId,
                        ["isCurrentShip"] = false
                    };
                    if (!string.IsNullOrEmpty(s["Name"]?.Value<string>())) data["shipName"] = s["Name"]!.Value<string>();
                    if (s["Value"].GetLong() is long value) data["shipHullValue"] = value;

                    if (s["InTransit"].GetBool() != true)
                    {
                        var sys = s["StarSystem"]?.Value<string>();
                        if (!string.IsNullOrEmpty(sys)) data["starsystemName"] = sys;
                        if (s["ShipMarketID"].GetLong() is long shipMarketId) data["marketID"] = shipMarketId;
                    }

                    sink("setCommanderShip", ts, data);
                }
            }
        }

        private void EnqueuePromotion(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            var ranks = new JArray();
            string[] rankKeys = ["Combat", "Trade", "Explore", "Soldier", "Exobiologist", "Empire", "Federation", "CQC"];

            foreach (var key in rankKeys)
            {
                if (raw[key] is null) continue;

                int val = raw[key].GetInt() ?? 0;
                if (ctx.KnownRanks != null)
                    ctx.KnownRanks[key] = val;

                ranks.Add(new JObject
                {
                    ["rankName"] = key.ToLowerInvariant(),
                    ["rankValue"] = val,
                    ["rankProgress"] = 0.0
                });
            }

            if (ranks.Count > 0)
                sink("setCommanderRankPilot", ts, new JObject { ["items"] = ranks });
        }

        private void EnqueueSetUserShipName(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            if (ctx.IsCrew) return;

            var shipType = raw["Ship"]?.Value<string>()?.ToLowerInvariant();
            long shipId = raw["ShipID"].GetLong() ?? -1;
            if (!IsPlayerShip(shipType) || shipId < 0) return;

            var data = new JObject
            {
                ["shipType"] = shipType,
                ["shipGameID"] = shipId,
                ["isCurrentShip"] = true
            };

            var userShipName = raw["UserShipName"]?.Value<string>();
            var userShipId = raw["UserShipId"]?.Value<string>();
            if (!string.IsNullOrEmpty(userShipName)) data["shipName"] = userShipName;
            if (!string.IsNullOrEmpty(userShipId)) data["shipIdent"] = userShipId;

            sink("setCommanderShip", ts, data);
        }

        private void EnqueueShipyardTransfer(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            if (ctx.IsCrew)
                return;

            var shipType = raw["ShipType"]?.Value<string>()?.ToLowerInvariant();
            long shipId = raw["ShipID"].GetLong() ?? -1;
            if (!IsPlayerShip(shipType) || shipId < 0)
                return;

            // Ensure the ship exists in Inara's fleet first (setCommanderShip auto-adds if missing, whereas setCommanderShipTransfer does not)
            var preReg = new JObject
            {
                ["shipType"] = shipType,
                ["shipGameID"] = shipId,
                ["isCurrentShip"] = false
            };
            if (!string.IsNullOrEmpty(ctx.System))
                preReg["starsystemName"] = ctx.System;
            if (!string.IsNullOrEmpty(ctx.Station))
                preReg["stationName"] = ctx.Station;

            sink("setCommanderShip", ts, preReg);

            var data = new JObject
            {
                ["shipType"] = shipType,
                ["shipGameID"] = shipId
            };

            if (!string.IsNullOrEmpty(ctx.System)) data["starsystemName"] = ctx.System;
            if (!string.IsNullOrEmpty(ctx.Station)) data["stationName"] = ctx.Station;
            if (raw["MarketID"].GetLong() is long marketId) data["marketID"] = marketId;
            if (raw["TransferTime"].GetInt() is int time) data["transferTime"] = time;

            sink("setCommanderShipTransfer", ts, data);
        }

        private void EnqueueEngineerProgress(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            if (raw["Engineers"] is not JArray engineers)
                return;

            var items = new JArray();
            foreach (var eng in engineers.OfType<JObject>())
            {
                var name = eng["Engineer"]?.Value<string>();
                var progress = eng["Progress"]?.Value<string>();
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(progress))
                    continue;

                var entry = new JObject
                {
                    ["engineerName"] = name,
                    ["rankStage"] = progress
                };

                if (eng["Rank"].GetInt() is int rank)
                    entry["rankValue"] = rank;

                items.Add(entry);
            }

            if (items.Count > 0)
                sink("setCommanderRankEngineer", ts, new JObject { ["items"] = items });
        }


        private void EnqueueCredits(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            if (raw["Credits"].GetLong() is not long credits)
                return;

            var data = new JObject { ["commanderCredits"] = credits };
            if (raw["Assets"].GetLong() is long assets) data["commanderAssets"] = assets;
            if (raw["Loan"].GetLong() is long loan) data["commanderLoan"] = loan;

            sink("setCommanderCredits", ts, data);
        }

        private void EnqueueLocation(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            var starSystem = raw["StarSystem"]?.Value<string>();
            if (string.IsNullOrEmpty(starSystem)) return;

            var data = new JObject { ["starsystemName"] = starSystem };
            if (raw["StarPos"] is JArray pos && pos.Count == 3) data["starsystemCoords"] = pos.DeepClone();
            if (raw["StationName"]?.Value<string>() is string name) data["stationName"] = name;
            if (raw["MarketID"].GetLong() is long marketId) data["marketID"] = marketId;
            sink("setCommanderTravelLocation", ts, data);
            EnqueueMinorFactionReputation(sink, ts, raw);
        }

        private void EnqueueFsdJump(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            var starSystem = ctx.System;
            if (string.IsNullOrEmpty(starSystem)) return;

            var data = new JObject { ["starsystemName"] = starSystem };
            if (raw["StarPos"] is JArray pos && pos.Count == 3) data["starsystemCoords"] = pos.DeepClone();
            if (raw["JumpDist"].GetDouble() is double jDist) data["jumpDistance"] = jDist;
            if (!ctx.IsCrew && !ctx.IsTaxiShuttle && !ctx.IsTaxiDropship)
            {
                if (!string.IsNullOrEmpty(ctx.ShipType)) data["shipType"] = ctx.ShipType;
                if (ctx.ShipId >= 0) data["shipGameID"] = ctx.ShipId;
            }
            AppendTaxiFlags(data, ctx);
            sink("addCommanderTravelFSDJump", ts, data);
            EnqueueMinorFactionReputation(sink, ts, raw);
        }

        private void EnqueueDocked(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            var starSystem = ctx.System;
            var stationName = ctx.Station;
            if (string.IsNullOrEmpty(starSystem) || string.IsNullOrEmpty(stationName)) return;

            var data = new JObject { ["starsystemName"] = starSystem, ["stationName"] = stationName };
            if (raw["MarketID"].GetLong() is long marketId)
                data["marketID"] = marketId;
            if (!ctx.IsCrew && !ctx.IsTaxiShuttle && !ctx.IsTaxiDropship)
            {
                if (!string.IsNullOrEmpty(ctx.ShipType)) data["shipType"] = ctx.ShipType;
                if (ctx.ShipId >= 0) data["shipGameID"] = ctx.ShipId;
            }
            AppendTaxiFlags(data, ctx);
            sink("addCommanderTravelDock", ts, data);
        }
        private void EnqueueRanks(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            bool isProgress = string.Equals(raw["event"]?.Value<string>(), "Progress", StringComparison.OrdinalIgnoreCase);
            var ranks = new JArray();
            string[] rankKeys = ["Combat", "Trade", "Explore", "Soldier", "Exobiologist", "Empire", "Federation", "CQC"];

            foreach (var key in rankKeys)
            {
                if (raw[key].GetInt() is not int val)
                    continue;

                if (!isProgress)
                {
                    if (ctx.KnownRanks != null)
                        ctx.KnownRanks[key] = val;

                    ranks.Add(new JObject
                    {
                        ["rankName"] = key.ToLowerInvariant(),
                        ["rankValue"] = val
                    });
                }
                else if (ctx.KnownRanks != null && ctx.KnownRanks.TryGetValue(key, out int knownVal))
                {
                    ranks.Add(new JObject
                    {
                        ["rankName"] = key.ToLowerInvariant(),
                        ["rankValue"] = knownVal,
                        ["rankProgress"] = Math.Round(val / 100.0, 4)
                    });
                }
            }

            if (ranks.Count > 0)
                sink("setCommanderRankPilot", ts, new JObject { ["items"] = ranks });
        }

        private void EnqueueReputation(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            var reps = new JArray();
            string[] factions = ["Empire", "Federation", "Alliance"];
            foreach (var faction in factions)
            {
                if (raw[faction].GetDouble() is not double rep)
                    continue;
                reps.Add(new JObject
                {
                    ["majorfactionName"] = faction,
                    ["majorfactionReputation"] = Math.Round(rep / 100.0, 4)
                });
            }

            if (reps.Count > 0)
                sink("setCommanderReputationMajorFaction", ts, new JObject { ["items"] = reps });
        }

        private void EnqueueMaterials(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            var items = new JArray();
            string[] categories = ["Raw", "Manufactured", "Encoded"];
            foreach (var category in categories)
            {
                if (raw[category] is not JArray arr) continue;
                foreach (var mat in arr.OfType<JObject>())
                {
                    var name = mat["Name"]?.Value<string>();
                    if (string.IsNullOrEmpty(name)) continue;
                    items.Add(new JObject { ["itemName"] = name, ["itemCount"] = mat["Count"].GetInt() is int count ? count : 0 });
                }
            }
            sink("setCommanderInventoryMaterials", ts, new JObject { ["items"] = items });
        }

        private void EnqueueCargo(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            var vessel = raw["Vessel"]?.Value<string>();
            if (!string.IsNullOrEmpty(vessel) && !string.Equals(vessel, "Ship", StringComparison.OrdinalIgnoreCase))
                return;

            JObject source = raw;
            if (raw["Inventory"] is not JArray)
            {
                if ((DateTime.UtcNow - ts).Duration() > TimeSpan.FromMinutes(2)
                    || string.IsNullOrEmpty(_currentCommander?.JournalPath))
                    return;

                var filePath = Path.Combine(_currentCommander.JournalPath, "Cargo.json");
                if (!File.Exists(filePath))
                    return;

                try
                {
                    source = JObject.Parse(File.ReadAllText(filePath));
                }
                catch
                {
                    return;
                }
            }

            if (source["Inventory"] is not JArray inv) return;

            var items = new JArray();
            foreach (var item in inv.OfType<JObject>())
            {
                var name = item["Name"]?.Value<string>()?.ToLowerInvariant();
                int count = item["Count"].GetInt() ?? 0;
                if (string.IsNullOrEmpty(name) || count <= 0) continue;

                var entry = new JObject { ["itemName"] = name, ["itemCount"] = count };
                if (item["Stolen"] is { Type: not JTokenType.Null } stolenTok)
                {
                    entry["isStolen"] = stolenTok.Type == JTokenType.Boolean
                        ? stolenTok.Value<bool>()
                        : (stolenTok.Value<int?>() ?? 0) > 0;
                }
                if (item["MissionID"].GetLong() is long missionID)
                    entry["missionGameID"] = missionID;
                items.Add(entry);
            }

            sink("setCommanderInventoryCargo", ts, new JObject { ["items"] = items });
        }

        private void EnqueueShipyardSwap(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            if (ctx.IsCrew)
                return;

            // If the old ship was stored at the current station, record its docked location
            var storeOldShip = raw["StoreOldShip"]?.Value<string>()?.ToLowerInvariant();
            long storeShipId = raw["StoreShipID"].GetLong() ?? -1;
            if (IsPlayerShip(storeOldShip) && storeShipId >= 0)
            {
                var oldData = new JObject
                {
                    ["shipType"] = storeOldShip,
                    ["shipGameID"] = storeShipId,
                    ["isCurrentShip"] = false
                };
                if (!string.IsNullOrEmpty(ctx.System)) oldData["starsystemName"] = ctx.System;
                if (!string.IsNullOrEmpty(ctx.Station)) oldData["stationName"] = ctx.Station;
                sink("setCommanderShip", ts, oldData);
            }

            // If the old ship was sold during the swap, remove it from the fleet
            var sellOldShip = raw["SellOldShip"]?.Value<string>()?.ToLowerInvariant();
            long sellShipId = raw["SellShipID"].GetLong() ?? -1;
            if (IsPlayerShip(sellOldShip) && sellShipId >= 0)
            {
                sink("delCommanderShip", ts, new JObject
                {
                    ["shipType"] = sellOldShip,
                    ["shipGameID"] = sellShipId
                });
            }

            // Set the newly swapped ship as current
            EnqueueShipInfo(sink, ts, raw, ctx);
        }

        private void EnqueueShipInfo(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            if (ctx.IsCrew)
                return;

            var shipType = raw["Ship"]?.Value<string>()?.ToLowerInvariant() ?? raw["ShipType"]?.Value<string>()?.ToLowerInvariant();
            long shipId = raw["ShipID"].GetLong() ?? -1;
            if (!IsPlayerShip(shipType) || shipId < 0)
                return;

            var data = new JObject { ["shipType"] = shipType, ["shipGameID"] = shipId, ["isCurrentShip"] = true };
            if (!string.IsNullOrEmpty(raw["ShipName"]?.Value<string>())) data["shipName"] = raw["ShipName"]!.Value<string>();
            if (!string.IsNullOrEmpty(raw["ShipIdent"]?.Value<string>())) data["shipIdent"] = raw["ShipIdent"]!.Value<string>();
            if (raw["HullValue"].GetLong() is long hullVal) data["shipHullValue"] = hullVal;
            if (raw["ModulesValue"].GetLong() is long modValue) data["shipModulesValue"] = modValue;
            if (raw["Rebuy"].GetLong() is long rebuy) data["shipRebuyCost"] = rebuy;
            if (!string.IsNullOrEmpty(ctx.System)) data["starsystemName"] = ctx.System;
            if (!string.IsNullOrEmpty(ctx.Station)) data["stationName"] = ctx.Station;
            if (raw["Hot"].GetBool() is bool isHot) data["isHot"] = isHot;
            if (raw["MaxJumpRange"].GetDouble() is double maxJump && maxJump > 0) data["shipMaxJumpRange"] = maxJump;
            if (raw["CargoCapacity"].GetInt() is int cargoCap && cargoCap >= 0) data["shipCargoCapacity"] = cargoCap;

            sink("setCommanderShip", ts, data);
        }

        private void EnqueueLoadout(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            if (ctx.IsCrew)
                return;
            var shipType = raw["Ship"]?.Value<string>()?.ToLowerInvariant();
            long shipId = raw["ShipID"].GetLong() ?? -1;
            if (!IsPlayerShip(shipType) || shipId < 0)
                return;

            EnqueueShipInfo(sink, ts, raw, ctx);
            if (string.IsNullOrEmpty(shipType) || shipId < 0 || raw["Modules"] is not JArray modules)
                return;

            var loadout = new JArray();

            foreach (var mod in modules.OfType<JObject>())
            {
                var slot = mod["Slot"]?.Value<string>()?.ToLowerInvariant();
                var item = mod["Item"]?.Value<string>()?.ToLowerInvariant();
                if (string.IsNullOrEmpty(slot) || string.IsNullOrEmpty(item))
                    continue;

                // Skip cosmetic / vanity slots that Inara does not store in shipLoadout
                if (slot.StartsWith("paintjob", StringComparison.OrdinalIgnoreCase)
                    || slot.StartsWith("decal", StringComparison.OrdinalIgnoreCase)
                    || slot.StartsWith("shipname", StringComparison.OrdinalIgnoreCase)
                    || slot.StartsWith("shipid", StringComparison.OrdinalIgnoreCase)
                    || slot.StartsWith("shipkit", StringComparison.OrdinalIgnoreCase)
                    || slot.StartsWith("bobble", StringComparison.OrdinalIgnoreCase)
                    || slot.Equals("vesselvoice", StringComparison.OrdinalIgnoreCase)
                    || slot.Equals("weaponcolour", StringComparison.OrdinalIgnoreCase)
                    || slot.Equals("enginecolour", StringComparison.OrdinalIgnoreCase)
                    || slot.Equals("stringlights", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var entry = new JObject
                {
                    ["slotName"] = slot,
                    ["itemName"] = item,
                    ["itemValue"] = mod["Value"].GetLong() ?? 0,
                    ["itemHealth"] = mod["Health"].GetDouble() ?? 1.0,
                    ["isOn"] = mod["On"].GetBool() ?? true,
                    ["itemPriority"] = mod["Priority"].GetInt() ?? 0
                };
                if (mod["AmmoInClip"].GetInt() is int ammoclip) entry["itemAmmoClip"] = ammoclip;
                if (mod["AmmoInHopper"].GetInt() is int ammoHop) entry["itemAmmoHopper"] = ammoHop;

                if (mod["Engineering"] is JObject eng)
                {
                    var engObj = new JObject();
                    if (eng["BlueprintName"]?.Value<string>() is string bName) engObj["blueprintName"] = bName;
                    if (eng["Level"].GetInt() is int level) engObj["blueprintLevel"] = level;
                    if (eng["Quality"].GetDouble() is double quality) engObj["blueprintQuality"] = quality;
                    if (eng["ExperimentalEffect"]?.Value<string>() is string eEffect) engObj["experimentalEffect"] = eEffect;

                    if (eng["Modifiers"] is JArray mods)
                    {
                        var modList = new JArray();
                        foreach (var m in mods.OfType<JObject>())
                        {
                            if (m["Label"]?.Value<string>() is not string label || m["Value"].GetDouble() is not double modVal)
                                continue;

                            modList.Add(new JObject
                            {
                                ["name"] = label,
                                ["value"] = modVal,
                                ["originalValue"] = m["OriginalValue"].GetDouble() ?? 0.0,
                                ["lessIsGood"] = (m["LessIsGood"].GetInt() ?? 0) == 1
                            });
                        }
                        if (modList.Count > 0) engObj["modifiers"] = modList;
                    }
                    entry["engineering"] = engObj;
                }
                loadout.Add(entry);
            }
            if (loadout.Count == 0)
                return;
            sink("setCommanderShipLoadout", ts, new JObject
            {
                ["shipType"] = shipType,
                ["shipGameID"] = shipId,
                ["shipLoadout"] = loadout
            });
        }

        private void EnqueueShipLocker(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            JObject source = raw;
            if (raw["Items"] == null && raw["Components"] == null && raw["Data"] == null && raw["Consumables"] == null)
            {
                if ((DateTime.UtcNow - ts).Duration() > TimeSpan.FromMinutes(2)
                    || string.IsNullOrEmpty(_currentCommander?.JournalPath))
                    return;

                var filePath = Path.Combine(_currentCommander.JournalPath, "ShipLocker.json");
                if (!File.Exists(filePath))
                    return;

                try
                {
                    source = JObject.Parse(File.ReadAllText(filePath));
                }
                catch
                {
                    return;
                }
            }

            var items = new JArray();
            var emptyCategories = new JArray();

            void AppendCategory(string jsonKey, string inaraItemType)
            {
                var totals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                if (source[jsonKey] is JArray arr)
                {
                    foreach (var entry in arr.OfType<JObject>())
                    {
                        var name = entry["Name"]?.Value<string>()?.ToLowerInvariant();
                        int count = entry["Count"].GetInt() ?? 0;
                        if (string.IsNullOrEmpty(name) || count <= 0) continue;

                        totals[name] = totals.GetValueOrDefault(name) + count;
                    }
                }

                if (totals.Count == 0)
                {
                    emptyCategories.Add(new JObject
                    {
                        ["itemType"] = inaraItemType,
                        ["itemLocation"] = "ShipLocker"
                    });
                    return;
                }

                foreach (var kvp in totals)
                {
                    items.Add(new JObject
                    {
                        ["itemName"] = kvp.Key,
                        ["itemCount"] = kvp.Value,
                        ["itemType"] = inaraItemType,
                        ["itemLocation"] = "ShipLocker"
                    });
                }
            }

            AppendCategory("Items", "Item");
            AppendCategory("Components", "Component");
            AppendCategory("Data", "Data");
            AppendCategory("Consumables", "Consumable");

            if (emptyCategories.Count > 0)
                sink("resetCommanderInventory", ts, new JObject { ["items"] = emptyCategories });

            if (items.Count > 0)
                sink("setCommanderInventory", ts, new JObject { ["items"] = items });
        }

        private void EnqueueShipyardNew(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            if (ctx.IsCrew) return;

            var shipType = raw["ShipType"]?.Value<string>()?.ToLowerInvariant();
            long shipId = raw["NewShipID"].GetLong() ?? -1;
            if (!IsPlayerShip(shipType) || shipId < 0)
                return;

            sink("addCommanderShip", ts, new JObject
            {
                ["shipType"] = shipType,
                ["shipGameID"] = shipId
            });
        }

        private void EnqueueShipyardBuy(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            if (ctx.IsCrew) return;

            var storeOldShip = raw["StoreOldShip"]?.Value<string>()?.ToLowerInvariant();
            long storeShipId = raw["StoreShipID"].GetLong() ?? -1;
            if (IsPlayerShip(storeOldShip) && storeShipId >= 0)
            {
                var oldData = new JObject
                {
                    ["shipType"] = storeOldShip,
                    ["shipGameID"] = storeShipId,
                    ["isCurrentShip"] = false
                };
                if (!string.IsNullOrEmpty(ctx.System)) oldData["starsystemName"] = ctx.System;
                if (!string.IsNullOrEmpty(ctx.Station)) oldData["stationName"] = ctx.Station;
                sink("setCommanderShip", ts, oldData);
            }

            var sellOldShip = raw["SellOldShip"]?.Value<string>()?.ToLowerInvariant();
            long sellShipId = raw["SellShipID"].GetLong() ?? -1;
            if (IsPlayerShip(sellOldShip) && sellShipId >= 0)
            {
                sink("delCommanderShip", ts, new JObject
                {
                    ["shipType"] = sellOldShip,
                    ["shipGameID"] = sellShipId
                });
            }
        }

        private void EnqueueShipyardSell(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            var shipType = raw["ShipType"]?.Value<string>()?.ToLowerInvariant();
            long shipId = raw["SellShipID"].GetLong() ?? -1;
            if (!string.IsNullOrEmpty(shipType) && shipId >= 0)
                sink("delCommanderShip", ts, new JObject { ["shipType"] = shipType, ["shipGameID"] = shipId });
        }
        private void EnqueueMissionAccepted(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, SessionContext ctx)
        {
            string missionId = raw["MissionID"]?.Value<string>() ?? string.Empty;
            var name = raw["Name"]?.Value<string>();
            if (string.IsNullOrEmpty(missionId) || string.IsNullOrEmpty(name)) return;

            var data = new JObject
            {
                ["missionName"] = name,
                ["missionGameID"] = missionId,
                ["influenceGain"] = raw["Influence"]?.Value<string>() ?? string.Empty,
                ["reputationGain"] = raw["Reputation"]?.Value<string>() ?? string.Empty,
            };
            if (!string.IsNullOrEmpty(ctx.System)) data["starsystemNameOrigin"] = ctx.System;
            if (raw["Faction"]?.Value<string>() is string faction) data["minorfactionNameOrigin"] = faction;
            if (raw["DestinationSystem"]?.Value<string>() is string dest) data["starsystemNameTarget"] = dest;
            if (raw["DestinationStation"]?.Value<string>() is string destStation) data["stationNameTarget"] = destStation;
            if (raw["TargetFaction"]?.Value<string>() is string tarFact) data["minorfactionNameTarget"] = tarFact;
            var expiryToken = raw["Expiry"];
            if (expiryToken is { Type: not JTokenType.Null })
            {
                DateTime expiryUtc = default;
                bool hasExpiry = expiryToken.Type == JTokenType.Date
                    ? (expiryUtc = expiryToken.Value<DateTime>().ToUniversalTime()) != default
                    : DateTime.TryParse(
                        expiryToken.Value<string>(),
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal,
                        out expiryUtc);

                if (hasExpiry)
                    data["missionExpiry"] = expiryUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
            }
            if (!string.IsNullOrEmpty(ctx.Station)) data["stationNameOrigin"] = ctx.Station;
            if (raw["Commodity"]?.Value<string>() is string commodity && !string.IsNullOrEmpty(commodity))
                data["commodityName"] = commodity.ToLowerInvariant();
            if (raw["Count"].GetInt() is int count && count > 0)
                data["commodityCount"] = count;
            if (raw["Target"]?.Value<string>() is string target && !string.IsNullOrEmpty(target))
                data["targetName"] = target;
            if (raw["TargetType"]?.Value<string>() is string targetType && !string.IsNullOrEmpty(targetType))
                data["targetType"] = targetType;
            if (raw["KillCount"].GetInt() is int killCount && killCount > 0)
                data["killCount"] = killCount;
            if (raw["PassengerType"]?.Value<string>() is string passengerType && !string.IsNullOrEmpty(passengerType))
                data["passengerType"] = passengerType;
            if (raw["PassengerCount"].GetInt() is int passengerCount && passengerCount > 0)
                data["passengerCount"] = passengerCount;
            if (raw["PassengerVIPs"].GetBool() is bool isVip)
                data["passengerIsVIP"] = isVip;
            if (raw["PassengerWanted"].GetBool() is bool isWanted)
                data["passengerIsWanted"] = isWanted;

            sink("addCommanderMission", ts, data);
        }

        private void EnqueueMissionCompleted(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw, bool isLive)
        {
            string missionId = raw["MissionID"]?.Value<string>()?.ToLowerInvariant() ?? string.Empty;
            if (string.IsNullOrEmpty(missionId))
                return;

            var data = new JObject { ["missionGameID"] = missionId };
            if (raw["Reward"].GetLong() is long reward) data["rewardCredits"] = reward;
            if (raw["Donation"].GetLong() is long donation) data["donationCredits"] = donation;

            if (raw["Permits"] is JArray permits)
            {
                var rewardPermits = new JArray();
                foreach (var permit in permits.OfType<JObject>())
                {
                    var sys = permit["Starsystem"]?.Value<string>();
                    if (!string.IsNullOrEmpty(sys))
                    {
                        rewardPermits.Add(new JObject { ["starsystemName"] = sys });
                        sink("addCommanderPermit", ts, new JObject
                        {
                            ["starsystemName"] = sys
                        });
                    }
                }
                if (rewardPermits.Count > 0)
                    data["rewardPermits"] = rewardPermits;
            }

            if (raw["CommodityReward"] is JArray commRewards && commRewards.Count > 0)
            {
                var arr = new JArray();
                foreach (var c in commRewards.OfType<JObject>())
                {
                    var itemName = c["Name"]?.Value<string>()?.ToLowerInvariant();
                    if (!string.IsNullOrEmpty(itemName) && c["Count"].GetInt() is int count && count > 0)
                        arr.Add(new JObject { ["itemName"] = itemName, ["itemCount"] = count });
                }
                if (arr.Count > 0)
                    data["rewardCommodities"] = arr;
            }

            if (raw["MaterialsReward"] is JArray matRewards)
            {
                var arr = new JArray();
                foreach (var m in matRewards.OfType<JObject>())
                {
                    var itemName = m["Name"]?.Value<string>()?.ToLowerInvariant();
                    if (!string.IsNullOrEmpty(itemName) && m["Count"].GetInt() is int count && count > 0)
                        arr.Add(new JObject { ["itemName"] = itemName, ["itemCount"] = count });
                }
                if (arr.Count > 0)
                    data["rewardMaterials"] = arr;

                if (isLive)
                    EnqueueMaterialListDelta(sink, "addCommanderInventoryMaterialsItem", ts, matRewards);
            }

            if (raw["FactionEffects"] is JArray factionEffects && factionEffects.Count > 0)
            {
                var effects = new JArray();
                foreach (var fe in factionEffects.OfType<JObject>())
                {
                    var faction = fe["Faction"]?.Value<string>();
                    if (string.IsNullOrEmpty(faction)) continue;

                    var entry = new JObject { ["minorfactionName"] = faction };
                    if (fe["ReputationTrend"]?.Value<string>() is string repTrend && !string.IsNullOrEmpty(repTrend))
                        entry["reputationGain"] = fe["Reputation"]?.Value<string>() ?? repTrend;
                    if (fe["Influence"] is JArray infArr && infArr.Count > 0 && infArr[0] is JObject firstInf)
                        entry["influenceGain"] = firstInf["Influence"]?.Value<string>();

                    effects.Add(entry);
                }
                if (effects.Count > 0)
                    data["minorfactionEffects"] = effects;
            }

            sink("setCommanderMissionCompleted", ts, data);
        }

        private void EnqueueMaterialDelta(Action<string, DateTime, JObject> sink, string inaraEvent, DateTime ts, string? name, int count)
        {
            if (string.IsNullOrEmpty(name) || count <= 0)
                return;

            sink(inaraEvent, ts, new JObject
            {
                ["itemName"] = name,
                ["itemCount"] = count
            });
        }

        private void EnqueueMaterialListDelta(Action<string, DateTime, JObject> sink, string inaraEvent, DateTime ts, JArray? list)
        {
            if (list == null)
                return;

            foreach (var entry in list.OfType<JObject>())
            {
                EnqueueMaterialDelta(
                    sink,
                    inaraEvent,
                    ts,
                    entry["Name"]?.Value<string>()?.ToLowerInvariant(),
                    entry["Count"].GetInt() ?? 0);
            }
        }

        private void EnqueueMaterialTrade(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            if (raw["Paid"] is JObject paid)
            {
                EnqueueMaterialDelta(
                    sink,
                    "delCommanderInventoryMaterialsItem",
                    ts,
                    paid["Material"]?.Value<string>()?.ToLowerInvariant(),
                    paid["Quantity"].GetInt() ?? 0);
            }

            if (raw["Received"] is JObject received)
            {
                EnqueueMaterialDelta(
                    sink,
                    "addCommanderInventoryMaterialsItem",
                    ts,
                    received["Material"]?.Value<string>()?.ToLowerInvariant(),
                    received["Quantity"].GetInt() ?? 0);
            }
        }

        private void EnqueueMissionStatus(Action<string, DateTime, JObject> sink, string inaraEventName, DateTime ts, JObject raw)
        {
            string missionId = raw["MissionID"]?.Value<string>()?.ToLowerInvariant() ?? string.Empty;
            if (string.IsNullOrEmpty(missionId))
                return;
            sink(inaraEventName, ts, new JObject { ["missionGameID"] = missionId });
        }

        private void EnqueueCommunityGoal(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            if (raw["CurrentGoals"] is not JArray goals)
                return;
            foreach (var cg in goals.OfType<JObject>())
            {
                int cgId = cg["CGID"].GetInt() ?? 0;
                if (cgId <= 0) continue;

                var data = new JObject
                {
                    ["communitygoalGameID"] = cgId,
                    ["communitygoalName"] = cg["Title"]?.Value<string>() ?? string.Empty,
                    ["starsystemName"] = cg["SystemName"]?.Value<string>() ?? string.Empty,
                    ["stationName"] = cg["MarketName"]?.Value<string>() ?? string.Empty,
                    ["topRankSize"] = cg["TopRankSize"].GetInt() ?? 0,
                    ["isCompleted"] = cg["IsComplete"].GetBool() ?? false,
                    ["contributorsNum"] = cg["NumContributors"].GetInt() ?? 0,
                    ["contributionsTotal"] = cg["CurrentTotal"].GetLong() ?? 0
                };
                if (cg["Expiry"] is { Type: not JTokenType.Null } cgExp)
                {
                    data["goalExpiry"] = cgExp.Type == JTokenType.Date
                        ? cgExp.Value<DateTime>().ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture)
                        : cgExp?.Value<string>() ?? string.Empty;
                }
                data["tierReached"] = int.TryParse(
                    cg["TierReached"]?.Value<string>()?.Replace("Tier", "", StringComparison.OrdinalIgnoreCase).Trim(),
                    out int tier) ? tier : 0;

                if (int.TryParse(
                    cg["TopTier"]?["Name"]?.Value<string>()?.Replace("Tier", "", StringComparison.OrdinalIgnoreCase).Trim(),
                    out int maxTier))
                {
                    data["tierMax"] = maxTier;
                }
                sink("setCommunityGoal", ts, data);
                sink("setCommanderCommunityGoalProgress", ts, new JObject
                {
                    ["communitygoalGameID"] = cgId,
                    ["contribution"] = cg["PlayerContribution"].GetLong() ?? 0,
                    ["percentileBand"] = cg["PlayerPercentileBand"].GetInt() ?? 0,
                    ["percentileBandReward"] = cg["Bonus"].GetLong() ?? 0,
                    ["isTopRank"] = cg["PlayerInTopRank"].GetBool() ?? false
                });
            }
        }

        private void EnqueueMinorFactionReputation(Action<string, DateTime, JObject> sink, DateTime ts, JObject raw)
        {
            if (raw["Factions"] is not JArray factions)
                return;

            var items = new JArray();
            foreach (var faction in factions.OfType<JObject>())
            {
                var name = faction["Name"]?.Value<string>();
                if (string.IsNullOrEmpty(name) || faction["MyReputation"].GetDouble() is not double myRep)
                    continue;
                items.Add(new JObject
                {
                    ["minorfactionName"] = name,
                    ["minorfactionReputation"] = Math.Round(myRep / 100.0, 4)
                });
            }

            if (items.Count > 0)
                sink("setCommanderReputationMinorFaction", ts, new JObject { ["items"] = items });
        }


        public void TriggerHistorySync(JournalCommander? commander = null, bool force = false)
        {
            var target = commander ?? _currentCommander;

            if (target is not { CanUseInara: true })
                return;
            if (!force && _isHistorySyncRunning && _activeHistoryCmdrId == target.Id)
                return;
            _activeHistoryCmdrId = target.Id;
            _historySyncCts?.Cancel();
            _historySyncCts?.Dispose();
            _historySyncCts = new CancellationTokenSource();
            var ct = _historySyncCts.Token;

            _isHistorySyncRunning = true;
            _ = Task.Run(async () =>
            {
                try
                {
                    await _historyUploadLock.WaitAsync(ct);
                    try
                    {
                        await SyncMissedHistoryAsync(target, ct);
                    }
                    finally
                    {
                        _historyUploadLock.Release();
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    appLog.Error("Inara", $"History sync failed: {ex.Message}", ex);
                }
                finally
                {
                    _isHistorySyncRunning = false;
                }
            }, ct);
        }

        private async Task SyncMissedHistoryAsync(JournalCommander cmdr, CancellationToken ct)
        {
            try
            {
                // First-time sync caps at 28 days; subsequent syncs resume from LastInaraSyncUtc + 1s
                var defaultStart = DateTime.UtcNow.AddDays(-28);
                var startUtc = cmdr.LastInaraSyncUtc > defaultStart
                    ? cmdr.LastInaraSyncUtc.AddSeconds(1)
                    : defaultStart;

                // Avoid re-syncing events that just arrived in the last 5 minutes (handled by live queue)
                var cutoffUtc = DateTime.UtcNow - _eventAgeLimit;
                if (startUtc >= cutoffUtc)
                    return;

                var rawEntries = new List<JournalEntry>();
                await _database.GetJournalsStream(
                    cmdr.Id,
                    EventsToParse.Keys.ToList(),
                    startUtc,
                    entry =>
                    {
                        if (!ct.IsCancellationRequested)
                        {
                            var entryUtc = entry.TimeStamp.ToUniversalTime();
                            if (entryUtc >= startUtc && entryUtc <= cutoffUtc)
                                rawEntries.Add(entry);
                        }
                        return Task.CompletedTask;
                    },
                    progress: null);

                if (ct.IsCancellationRequested || rawEntries.Count == 0)
                    return;

                // Sort chronologically and map into historical InaraEventItems
                var ordered = rawEntries.OrderBy(e => e.TimeStamp).ToList();
                var mapped = BuildHistoricalEvents(ordered);
                if (mapped.Count == 0)
                    return;
                var confirmedUtc = await _inaraService.UploadHistoricalBatchAsync(
                        mapped,
                        ct,
                        chunkUtc =>
                        {
                            if (chunkUtc > cmdr.LastInaraSyncUtc)
                            {
                                cmdr.LastInaraSyncUtc = chunkUtc;
                                _database.UpdateCommanderInaraSync(cmdr.Id, chunkUtc);
                            }
                        });
                if (confirmedUtc.HasValue && !ct.IsCancellationRequested)
                {
                    _database.UpdateCommanderInaraSync(cmdr.Id, confirmedUtc.Value);
                    if (_currentCommander?.Id == cmdr.Id)
                        _currentCommander = _currentCommander with { LastInaraSyncUtc = confirmedUtc.Value };
                }
            }
            catch (OperationCanceledException)
            {
                // Expected on commander switch or shutdown
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Inara] History sync error: {ex}");
                appLog.Error("Inara", $"History sync failed: {ex.Message}", ex);
            }
        }

        private List<InaraEventItem> BuildHistoricalEvents(List<JournalEntry> orderedEntries)
        {
            var collector = new List<InaraEventItem>();
            // Seed from the live context so a sync that starts mid-session still knows the ship and ranks
            var live = _liveContext;
            var histContext = new SessionContext
            {
                KnownRanks = live.KnownRanks is null
                    ? new(StringComparer.OrdinalIgnoreCase)
                    : new(live.KnownRanks, StringComparer.OrdinalIgnoreCase),
                ShipType = live.ShipType,
                ShipId = live.ShipId,
                GameVersion = live.GameVersion,
                CommanderName = live.CommanderName,
                IsCrew = StartsOnCrew(orderedEntries, live.IsCrew)
            };
            // Temporarily capture mapped events into collector without touching live _batchQueue
            foreach (var entry in orderedEntries)
            {
                if (entry.OriginalEvent is not { } raw)
                    continue;
                UpdateSessionContext(ref histContext, entry.EventType, raw);
                // Skip Legacy (3.8) and beta journal entries
                if (!JournalUploadRules.IsLiveGameVersion(histContext.GameVersion))
                    continue;
                if (histContext.IsNonMainGame || histContext.IsCrew)
                    continue;
                var ts = entry.TimeStamp.ToUniversalTime();
                MapEventToSink(
                    entry.EventType,
                    ts,
                    raw,
                    histContext,
                    (name, timestamp, data) => collector.Add(new InaraEventItem(name, timestamp, data)), false);

            }

            // Keep all travel/mission events, but only the LATEST snapshot for each SnapshotEventName
            var latestSnapshots = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < collector.Count; i++)
            {
                var key = GetSnapshotKey(collector[i]);
                if (key != null)
                    latestSnapshots[key] = i;
            }

            var finalEvents = new List<InaraEventItem>(collector.Count);
            for (int i = 0; i < collector.Count; i++)
            {
                var ev = collector[i];
                var key = GetSnapshotKey(ev);
                if (key != null && latestSnapshots[key] != i)
                    continue;

                finalEvents.Add(ev);
            }

            return finalEvents;
        }

        /// <summary>The entries can start part way through a crew session, the first event to leave or join one tells us.</summary>
        private static bool StartsOnCrew(List<JournalEntry> orderedEntries, bool isOnCrewNow)
        {
            foreach (var entry in orderedEntries)
            {
                switch (entry.EventType)
                {
                    case JournalTypeEnum.QuitACrew:
                        return true;
                    case JournalTypeEnum.Disembark:
                        return entry.OriginalEvent?["Multicrew"].GetBool() ?? false;
                    case JournalTypeEnum.JoinACrew:
                    case JournalTypeEnum.Embark:
                    case JournalTypeEnum.LoadGame:
                        return false;
                }
            }

            return isOnCrewNow;
        }

        private static string? GetSnapshotKey(InaraEventItem ev)
        {
            if (!SnapshotEventNames.Contains(ev.EventName))
                return null;

            return ev.EventName switch
            {
                "setCommanderShipLoadout" => $"setCommanderShipLoadout:{ev.EventData["shipGameID"]}",
                "setCommanderSuitLoadout" => $"setCommanderSuitLoadout:{ev.EventData["loadoutGameID"]}",
                "setCommunityGoal" => $"setCommunityGoal:{ev.EventData["communitygoalGameID"]}",
                "setCommanderCommunityGoalProgress" => $"setCommanderCommunityGoalProgress:{ev.EventData["communitygoalGameID"]}",
                _ => ev.EventName
            };
        }

        private static void AppendTaxiFlags(JObject data, SessionContext ctx)
        {
            if (ctx.IsTaxiShuttle) data["isTaxiShuttle"] = true;
            if (ctx.IsTaxiDropship) data["isTaxiDropship"] = true;
        }
    }
}