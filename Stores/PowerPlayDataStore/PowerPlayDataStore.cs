using ODEliteTracker.Models.PowerPlay;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;
using ODMVVM.Helpers;

namespace ODEliteTracker.Stores
{
    public sealed partial class PowerPlayDataStore : LogProcessorBase
    {
        public PowerPlayDataStore(IManageJournalEvents journalManager)
        {
            this.journalManager = journalManager;
            this.journalManager.RegisterLogProcessor(this);

            previousCycle = EliteHelpers.PreviousThursday(1);
            currentCycle = EliteHelpers.PreviousThursday();
            nextCycle = EliteHelpers.NextThursday();
        }

        private readonly IManageJournalEvents journalManager;
        private DateTime previousCycle;
        private DateTime currentCycle;
        private DateTime nextCycle;
        private DateTime? lastActivity;
        private Dictionary<string, int> activities = [];
        private bool inPowerplayCZ = false;
        private ulong currentSystemAddress;
        private bool odyssey;
        private int storedMerits;
        private Dictionary<ulong, PowerPlaySystem> systems = [];
        public override string StoreName => "PowerPlay";
        public PowerPlaySystem? CurrentSystem => systems.Values.FirstOrDefault(x => x.Address == currentSystemAddress);

        public DateTime PreviousCycle => previousCycle;
        public DateTime CurrentCycle => currentCycle;

        public TimeSpan CycleRemaining => nextCycle - DateTime.UtcNow;

        public IEnumerable<PowerPlaySystem> Systems => systems.Values;

        private PledgeData? pledgeData;
        public PledgeData? PledgeData
        {
            get { return pledgeData; }
            set
            {
                pledgeData = value;
                if (IsLive)
                    PledgeDataUpdated?.Invoke(this, pledgeData);
            }
        }

        public ODEventHandler<PledgeData?> PledgeDataUpdated = new();
        public ODEventHandler<PowerPlaySystem> SystemUpdated = new();
        public ODEventHandler<PowerPlaySystem> SystemAdded = new();
        public ODEventHandler<PowerPlaySystem> SystemCycleUpdated = new();
        public ODEventHandler<int> MeritsEarned = new();
        public ODEventHandler CyclesUpdated = new();
        public override DateTime GetJournalAge(DateTime defaultAge)
        {
            return previousCycle;
        }

        public override void RunAfterParsingHistory()
        {
            base.RunAfterParsingHistory();
        }

        public override void ClearData()
        {
            IsLive = false;
            systems.Clear();
            PledgeData = null;
        }

        public override void Dispose()
        {
            this.journalManager.UnregisterLogProcessor(this);
        }
    }
}