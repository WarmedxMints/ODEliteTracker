using ODEliteTracker.Models.Missions;
using ODEliteTracker.Services;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;

namespace ODEliteTracker.Stores
{
    public sealed partial class TradeMissionStore : LogProcessorBase
    {
        public TradeMissionStore(IManageJournalEvents journalManager)
        {
            this.journalManager = journalManager;
            this.journalManager.RegisterLogProcessor(this);
        }

        private IManageJournalEvents journalManager;
        private readonly List<TradeMission> missions = [];

        private readonly string[] validMissionNames = ["Mission_Collect", "Mission_Delivery", "Mission_Mining", "Mission_Altruism"];
        private ulong CurrentSystemAddress;
        private string CurrentSystemName = "Unknown";
        private ulong CurrentMarketID;
        private string CurrentStationName = "Unknown";
        private bool odyssey;
        public override string StoreName => "Trade Mission";
        public List<TradeMission> Missions { get { return missions; } }

        //Operations send their own missions list, which must not clear the main game missions
        private bool inMainGame;

        public ODEventHandler<TradeMission> OnMissionAddedEvent = new();
        public ODEventHandler<TradeMission> OnMissionUpdatedEvent = new();
        public ODEventHandler<TradeMission> OnCargoDepot = new();
        public ODEventHandler OnMissionsUpdatedEvent = new();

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