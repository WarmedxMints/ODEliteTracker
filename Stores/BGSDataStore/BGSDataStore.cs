using ODEliteTracker.Database;
using ODEliteTracker.Database.DTOs;
using ODEliteTracker.Models.BGS;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Missions;
using ODEliteTracker.Services;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;
using ODMVVM.Helpers;

namespace ODEliteTracker.Stores
{
    public sealed partial class BGSDataStore : LogProcessorBase
    {
        public BGSDataStore(IManageJournalEvents journalManager,
            IODDatabaseProvider databaseProvider,
            TickDataStore tickData,
            SharedDataStore sharedData)
        {
            this.journalManager = journalManager;
            this.tickDataStore = tickData;
            this.sharedData = sharedData;
            this.tickDataStore.NewTick += OnNewTick;
            this.tickContainer = new(tickDataStore.BGSTickData);
            this.databaseProvider = (ODEliteTrackerDatabaseProvider)databaseProvider;
            lastThursday = EliteHelpers.PreviousThursday();

            this.journalManager.RegisterLogProcessor(this);
        }

        private IManageJournalEvents journalManager;
        private readonly TickDataStore tickDataStore;
        private readonly SharedDataStore sharedData;
        private readonly ODEliteTrackerDatabaseProvider databaseProvider;
        private ulong CurrentSystemAddress;
        private string CurrentSystemName = "Unknown";
        private ulong CurrentMarketID;
        private string CurrentStationName = "Unknown";
        private string? currentSuperCruiseDestination;
        private bool odyssey;
        private DateTime lastThursday;

        private TickContainer tickContainer;
        private readonly List<BGSMission> missions = [];
        private readonly Dictionary<ulong, BGSStarSystem> systems = [];
        private readonly List<MegaShipScan> megaShipScans = [];
        private readonly Dictionary<string, string> shipTargets = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<BGSIgnoredSystems> bGSIgnoredSystems = [];
        private TickData? selectedTick;
        private BGSStarSystem? currentSystem;
        private Station? currentStation;
        private SystemWarManager czManager = new();
        private SettlementActivity settlementActivity = new();
        public BGSStarSystem? CurrentSystem => currentSystem;
        public List<BGSIgnoredSystems> BGSIgnoredSystems => bGSIgnoredSystems;
        public TickData? SelectedTick => selectedTick;
        public List<BGSTickData> TickData => tickContainer.TickData;
        public IEnumerable<BGSStarSystem> Systems => systems.Values;
        public IEnumerable<MegaShipScan> MegaShipScans => megaShipScans;
        public IEnumerable<BGSMission> Missions => missions;
        internal SettlementActivity SettlementActivity => settlementActivity;
        #region Events
        public ODEventHandler<BGSMission> MissionAddedEvent = new();
        public ODEventHandler<BGSMission> MissionUpdatedEvent = new();
        public ODEventHandler<BGSMission> CargoDepotEvent = new();
        public ODEventHandler MissionsUpdatedEvent = new();
        public ODEventHandler<BGSStarSystem> VouchersClaimedEvent = new();
        public ODEventHandler<Station?> CurrentStationUpdated = new();
        public ODEventHandler<BGSStarSystem> SystemUpdated = new();
        public ODEventHandler<BGSStarSystem> SystemAdded = new();
        public ODEventHandler MegaShipScansUpdated = new();
        public ODEventHandler OnNewTickDetected = new();
        internal event EventHandler<SettlementActivity> SettlementActivityUpdated
        {
            add { settlementActivity.ActivityUpdated += value; }
            remove { settlementActivity.ActivityUpdated -= value; }
        }
        #endregion

        public override string StoreName => "BGS Data";

        private readonly CrewTracker crew = new();

        private void UpdateMissionIfLive(BGSMission mission)
        {
            if (IsLive)
                MissionAddedEvent?.Invoke(this, mission);
        }

        public override void RunBeforeParsingHistory(int currentCmdrId)
        {
            var task = Task.Run(async () => { await tickDataStore.UpdateTickFromDatabase(); });
            task.Wait();
            var systems = databaseProvider.GetBGSIgnoredSystems();
            bGSIgnoredSystems.Clear();
            if (systems.Count > 0)
            {

                foreach (var system in systems)
                {
                    bGSIgnoredSystems.Add(system);
                }
            }
            this.tickContainer.UpdateTickData(tickDataStore.BGSTickData);
        }

        public override void RunAfterParsingHistory()
        {

            base.RunAfterParsingHistory();
            CheckForNewTick();

            CheckCurrentSystemVisited();
        }

        public override void ClearData()
        {
            crew.Reset();
            missions.Clear();
            systems.Clear();
            IsLive = false;
            megaShipScans.Clear();
            shipTargets.Clear();
            bGSIgnoredSystems.Clear();
        }
        public override void Dispose()
        {
            this.journalManager.UnregisterLogProcessor(this);
        }

        public override void SaveData()
        {
            databaseProvider.SetIgnoredBGSSystems(bGSIgnoredSystems);
        }
    }
}