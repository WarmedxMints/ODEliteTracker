using EliteJournalReader;
using ODEliteTracker.Database;
using ODEliteTracker.Models.Engineering;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;
using ODMVVM.Helpers.Engineering;
using System.Collections.Concurrent;

namespace ODEliteTracker.Stores
{
    /// <summary>
    /// What the commander has for engineering: ship materials, merc coins and engineers.
    /// The game lists all of these at login, and the events after that keep them up to date.
    /// </summary>
    public sealed partial class EngineeringDataStore : LogProcessorBase
    {
        public EngineeringDataStore(IManageJournalEvents journalManager, IODDatabaseProvider databaseProvider)
        {
            this.journalManager = journalManager;
            this.databaseProvider = (ODEliteTrackerDatabaseProvider)databaseProvider;

            this.journalManager.RegisterLogProcessor(this);
        }

        private readonly IManageJournalEvents journalManager;
        private readonly ODEliteTrackerDatabaseProvider databaseProvider;
        private int currentCommanderId = -1;
        private bool inOperation;

        //Replaced whole at login so that a view never reads a half filled list
        private ConcurrentDictionary<string, int> materials = NewMaterials();
        private ConcurrentDictionary<string, EngineerStanding> engineers = NewEngineers();

        /// <summary>Counts by journal name. Anything missing is 0.</summary>
        public IReadOnlyDictionary<string, int> Materials => materials;
        /// <summary>
        /// Null until known. The journal has no event for earning coins, so any earned show up at the next login.
        /// </summary>
        public long? MercCoins { get; private set; }
        public IEnumerable<EngineerStanding> Engineers => engineers.Values;
        /// <summary>The ship engineers that can be visited, for <see cref="EngineerRoutePlanner"/>.</summary>
        public IEnumerable<Engineer> UnlockedShipEngineers
        {
            get
            {
                var unlocked = engineers.Values.Where(x => x.IsUnlocked).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                return EngineeringRecipes.Engineers.Where(x => unlocked.Contains(x.Name));
            }
        }

        public ODEventHandler MaterialsUpdated = new();
        public ODEventHandler MercCoinsUpdated = new();
        public ODEventHandler EngineersUpdated = new();

        public override string StoreName => "Engineering";

        public override void RunBeforeParsingHistory(int currentCmdrId)
        {
            currentCommanderId = currentCmdrId;
            LoadBrokers();
        }

        public override DateTime GetJournalAge(DateTime defaultAge)
        {
            //Nothing before the last login is needed, however long ago that was
            var logins = new[] { JournalTypeEnum.Materials, JournalTypeEnum.Statistics }
                .Select(x => databaseProvider.GetLatestEventTime(currentCommanderId, x));

            return logins.Min() ?? defaultAge;
        }

        public override void ClearData()
        {
            IsLive = false;
            materials = NewMaterials();
            engineers = NewEngineers();
            ranks = null;
            MercCoins = null;
            inOperation = false;
            ClearBrokers();
        }

        public override void Dispose()
        {
            journalManager.UnregisterLogProcessor(this);
        }
    }
}
