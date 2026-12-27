using EliteJournalReader;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODJournalDatabase.JournalManagement;
using System.IO;

namespace ODEliteTracker.EventServer
{
    /// <summary>Passes on the events the user has chosen to send to their own server, with where the commander was.</summary>
    public sealed class EventServerLogProcessor : LogProcessorBase
    {
        private static readonly TimeSpan eventAgeLimit = TimeSpan.FromMinutes(5);

        /// <summary>These list everything there is each time, and the game often writes them again without a change. ShipLocker alone was half of what would be sent.</summary>
        private static readonly HashSet<JournalTypeEnum> fullLists =
        [
            JournalTypeEnum.ShipLocker, JournalTypeEnum.Backpack, JournalTypeEnum.Materials, JournalTypeEnum.Loadout, JournalTypeEnum.SuitLoadout,
            JournalTypeEnum.StoredModules, JournalTypeEnum.StoredShips, JournalTypeEnum.EngineerProgress, JournalTypeEnum.CarrierStats, JournalTypeEnum.Statistics
        ];

        private readonly EventServerService service;
        private readonly IManageJournalEvents journalManager;
        private int commanderId;
        private string? commanderName;
        private string? gameVersion;
        private string? system;
        private long? systemAddress;
        private string? station;
        private long? marketId;
        private bool isOnCrew;
        /// <summary>From GameModeChange. Operations have real bounties in a real system but temporary stations, so they are sent with the mode for the server to decide.</summary>
        private string gameMode = mainGame;
        private const string mainGame = "MainGame";
        private const string operation = "Operation";
        private readonly Dictionary<JournalTypeEnum, string> lastLists = [];
        private int listsVersion;
        /// <summary>The latest progress of the construction site the commander is docked at. The game writes it again after every delivery and about every 15 seconds, so only the last is sent.</summary>
        private EventServerItem? heldDepot;

        public EventServerLogProcessor(EventServerService service, IManageJournalEvents journalManager)
        {
            this.service = service;
            this.journalManager = journalManager;
            journalManager.RegisterLogProcessor(this);
        }

        public override string StoreName => "Event Server";
        public override bool ShowLogParserActivity => false;
        public string GameVersion => gameVersion ?? string.Empty;

        /// <summary>From the history only what is needed to know the game version and where the commander is.</summary>
        public override Dictionary<JournalTypeEnum, bool> EventsToParse { get; } =
            Enum.GetValues<JournalTypeEnum>().ToDictionary(
                x => x,
                x => x is JournalTypeEnum.Fileheader or JournalTypeEnum.LoadGame or JournalTypeEnum.GameModeChange
                    or JournalTypeEnum.JoinACrew or JournalTypeEnum.QuitACrew or JournalTypeEnum.Embark or JournalTypeEnum.Disembark
                    or JournalTypeEnum.Location or JournalTypeEnum.FSDJump or JournalTypeEnum.CarrierJump
                    or JournalTypeEnum.Docked or JournalTypeEnum.Undocked);

        public override DateTime GetJournalAge(DateTime defaultAge) => DateTime.UtcNow.AddDays(-1);

        public override void ClearData()
        {
            gameVersion = system = station = null;
            systemAddress = marketId = null;
            isOnCrew = false;
            gameMode = mainGame;
            heldDepot = null;
            lastLists.Clear();
        }

        public override void RunBeforeParsingHistory(int currentCmdrId)
        {
            commanderId = currentCmdrId;
            commanderName = journalManager.SelectedCommander is { } commander && commander.Id == currentCmdrId ? commander.Name : null;
            service.ApplySettings();
        }

        public override void ParseJournalEvent(JournalEntry evt)
        {
            // The selected commander changes before our state is reset, so ignore the new one's events until then
            if (evt.OriginalEvent is not { } raw || evt.CommanderID != commanderId)
                return;

            if (evt.EventType == JournalTypeEnum.GameModeChange)
                gameMode = raw.Value<string>("GameMode") is { Length: > 0 } mode ? mode : mainGame;
            // Such as Arena, which isn't the galaxy the rest is about
            if (gameMode is not (mainGame or operation))
                return;

            // Leaving, or a new session if the game didn't get to say so
            if (evt.EventType is JournalTypeEnum.Undocked or JournalTypeEnum.Shutdown or JournalTypeEnum.Fileheader or JournalTypeEnum.LoadGame
                or JournalTypeEnum.Location or JournalTypeEnum.Docked or JournalTypeEnum.FSDJump or JournalTypeEnum.CarrierJump)
                SendHeldDepot();

            UpdateBefore(evt.EventType, raw);

            if (IsLive
                && commanderName is not null
                && DateTime.UtcNow - evt.TimeStamp.ToUniversalTime() <= eventAgeLimit
                && JournalUploadRules.IsLiveGameVersion(gameVersion)
                && !IsLateScan(evt.EventType, raw)
                && service.IsWanted(commanderName, evt.EventType)
                && !IsUnchangedList(evt.EventType, raw))
            {
                var item = new EventServerItem(commanderName, GameVersion, evt.EventType, CreateEvent(evt, raw));
                if (evt.EventType == JournalTypeEnum.ColonisationConstructionDepot)
                    heldDepot = item;
                else
                    service.Add(item);
            }

            // The station is still sent with this
            if (evt.EventType == JournalTypeEnum.Undocked)
                SetStation(null);
        }

        /// <summary>The last scan of a species can be written after leaving the body, so where it says the commander is could be wrong. EDDN doesn't get it either.</summary>
        private static bool IsLateScan(JournalTypeEnum type, JObject raw)
            => type == JournalTypeEnum.ScanOrganic && raw.Value<string>("ScanType") is not ("Log" or "Sample");

        /// <summary>Whether it is the same as the last one sent, or has nothing in it as the game put the list in a separate file.</summary>
        private bool IsUnchangedList(JournalTypeEnum type, JObject raw)
        {
            if (!fullLists.Contains(type))
                return false;

            if (listsVersion != service.SettingsVersion)
            {
                listsVersion = service.SettingsVersion;
                lastLists.Clear();
            }

            var copy = (JObject)raw.DeepClone();
            copy.Remove("timestamp");
            copy.Remove("event");
            if (copy.Count == 0)
                return true;

            var list = copy.ToString(Formatting.None);
            if (lastLists.TryGetValue(type, out var last) && last == list)
                return true;

            lastLists[type] = list;
            return false;
        }

        private void SendHeldDepot()
        {
            // Can also be from closing the app, on another thread
            if (Interlocked.Exchange(ref heldDepot, null) is { } item)
                service.Add(item);
        }

        private void UpdateBefore(JournalTypeEnum type, JObject raw)
        {
            isOnCrew = JournalUploadRules.IsOnCrew(raw, isOnCrew, commanderName);

            switch (type)
            {
                case JournalTypeEnum.Fileheader:
                case JournalTypeEnum.LoadGame:
                    gameVersion = raw.Value<string>("gameversion") ?? gameVersion;
                    break;
                case JournalTypeEnum.Location:
                case JournalTypeEnum.FSDJump:
                case JournalTypeEnum.CarrierJump:
                    system = raw.Value<string>("StarSystem");
                    systemAddress = raw.Value<long?>("SystemAddress");
                    SetStation(raw);
                    break;
                case JournalTypeEnum.Docked:
                    system = raw.Value<string>("StarSystem") ?? system;
                    systemAddress = raw.Value<long?>("SystemAddress") ?? systemAddress;
                    SetStation(raw);
                    break;
            }
        }

        private void SetStation(JObject? raw)
        {
            station = raw?.Value<string>("StationName");
            marketId = raw?.Value<long?>("MarketID");
        }

        private string CreateEvent(JournalEntry evt, JObject raw)
        {
            var copy = (JObject)raw.DeepClone();
            // Frontier's id for the player's account
            copy.Remove("FID");

            return new JObject
            {
                // The same however many times it is sent, so the server can tell if it already has it
                ["Id"] = $"{Path.GetFileName(evt.Filename)}:{evt.Offset}",
                ["System"] = system,
                ["SystemAddress"] = systemAddress,
                ["Station"] = station,
                ["MarketID"] = marketId,
                ["Multicrew"] = isOnCrew,
                ["GameMode"] = gameMode,
                ["Event"] = copy
            }.ToString(Formatting.None);
        }

        public override void SaveData()
        {
            SendHeldDepot();
            Task.Run(() => service.FinishAsync(TimeSpan.FromSeconds(3)))
                .GetAwaiter()
                .GetResult();
        }
    }
}
