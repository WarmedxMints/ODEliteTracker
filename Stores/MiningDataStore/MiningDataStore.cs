using ODEliteTracker.Models.Mining;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;

namespace ODEliteTracker.Stores
{
    public sealed partial class MiningDataStore : LogProcessorBase
    {
        public MiningDataStore(IManageJournalEvents journalManager, SharedDataStore sharedData)
        {
            this.journalManager = journalManager;
            this.sharedData = sharedData;

            this.journalManager.RegisterLogProcessor(this);
            this.sharedData.ShipCargoUpdatedEvent += OnShipCargoUpdated;
        }

        private readonly IManageJournalEvents journalManager;
        private readonly SharedDataStore sharedData;

        private MiningSession? currentSession;
        private readonly List<MiningSession> sessions = [];
        private MiningProspector? latestProspector;
        internal MiningSession? CurrentSession => currentSession;
        internal List<MiningSession> Sessions => sessions;
        internal MiningProspector? LatestProspector => latestProspector;

        internal ODEventHandler CurrentSessionUpdated = new();
        internal ODEventHandler SessionsUpdated = new();
        internal ODEventHandler LatestProspectorUpdated = new();

        public override string StoreName => "Mining";

        public override void ClearData()
        {
            currentSession = null;
            sessions.Clear();
            latestProspector = null;
            IsLive = false;
        }

        public override void Dispose()
        {
            this.journalManager.UnregisterLogProcessor(this);
            this.sharedData.ShipCargoUpdatedEvent -= OnShipCargoUpdated;
        }
    }
}