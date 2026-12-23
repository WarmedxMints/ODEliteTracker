using ODEliteTracker.Models.Missions;
using ODEliteTracker.Services;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;

namespace ODEliteTracker.Stores
{
    public sealed partial class MassacreMissionStore : LogProcessorBase
    {
        public MassacreMissionStore(IManageJournalEvents journalManager)
        {
            this.journalManager = journalManager;
            this.journalManager.RegisterLogProcessor(this);
        }

        private IManageJournalEvents journalManager;
        private readonly List<MassacreMission> missions = [];

        private ulong CurrentSystemAddress;
        private string CurrentSystemName = "Unknown";
        private ulong CurrentMarketID;
        private string CurrentStationName = "Unknown";
        private bool odyssey;
        public override string StoreName => "Massacre Mission";
        public List<MassacreMission> Missions { get { return missions; } }

        public ODEventHandler<MassacreMission> MissionAddedEvent = new();
        public ODEventHandler<MassacreMission> MissionUpdatedEvent = new();
        public ODEventHandler MissionsUpdatedEvent = new();
        private bool inMainGame;

        private readonly CrewTracker crew = new();

        public override void ClearData()
        {
            crew.Reset();
            missions.Clear();
            IsLive = false;
        }

        public override void Dispose()
        {
            this.journalManager.UnregisterLogProcessor(this);
        }
    }
}