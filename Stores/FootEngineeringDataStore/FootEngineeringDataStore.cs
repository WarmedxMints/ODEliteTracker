using ODEliteTracker.Models.Engineering;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;
using System.Collections.Concurrent;

namespace ODEliteTracker.Stores
{
    /// <summary>
    /// What the commander has for on foot engineering: the ship locker, backpack, suits, weapons and loadouts.
    /// The game has no event for a modification being done. The locker is listed on the way out, and the modification with the next loadout.
    /// </summary>
    public sealed partial class FootEngineeringDataStore : LogProcessorBase
    {
        public FootEngineeringDataStore(IManageJournalEvents journalManager)
        {
            this.journalManager = journalManager;
            this.journalManager.RegisterLogProcessor(this);
        }

        private readonly IManageJournalEvents journalManager;
        private int currentCommanderId = -1;

        //Replaced whole so that a view never reads a half filled list
        private ConcurrentDictionary<string, int> locker = NewLocker();
        private ConcurrentDictionary<string, int> backpack = NewLocker();
        private ConcurrentDictionary<long, OwnedFootGear> gear = new();
        private ConcurrentDictionary<long, FootLoadout> loadouts = new();

        public IEnumerable<OwnedFootGear> Gear => gear.Values;
        public IEnumerable<FootLoadout> Loadouts => loadouts.Values;
        /// <summary>The loadout last worn, or null if not known.</summary>
        public long? CurrentLoadoutId { get; private set; }

        /// <summary>What is in the ship locker, by journal name.</summary>
        public IReadOnlyDictionary<string, int> Locker => locker;
        /// <summary>What is being carried, by journal name. It goes in the locker when boarding.</summary>
        public IReadOnlyDictionary<string, int> Backpack => backpack;

        /// <summary>For the ship locker and the backpack.</summary>
        public ODEventHandler LockerUpdated = new();
        public ODEventHandler GearUpdated = new();

        public override string StoreName => "Foot Engineering";

        public override void RunBeforeParsingHistory(int currentCmdrId) => currentCommanderId = currentCmdrId;

        //The game never lists every suit and weapon, so they have to be followed from the start
        public override DateTime GetJournalAge(DateTime defaultAge) => DateTime.MinValue;

        public override void ClearData()
        {
            IsLive = false;
            locker = NewLocker();
            backpack = NewLocker();
            gear = new();
            loadouts = new();
            CurrentLoadoutId = null;
        }

        public override void Dispose()
        {
            journalManager.UnregisterLogProcessor(this);
        }
    }
}
