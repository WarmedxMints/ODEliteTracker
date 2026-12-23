using ODEliteTracker.Database;
using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.Colonisation.Builds;
using ODEliteTracker.Models.Galaxy;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;

namespace ODEliteTracker.Stores
{
    public sealed partial class ColonisationStore : LogProcessorBase
    {
        public ColonisationStore(IManageJournalEvents journalManager, IODDatabaseProvider databaseProvider, BuildStatsHelper buildStatsHelper)
        {
            this.journalManager = journalManager;
            this.databaseProvider = (ODEliteTrackerDatabaseProvider)databaseProvider;
            constructionCommodities = buildStatsHelper.GetConstructionCommodities();
            this.journalManager.RegisterLogProcessor(this);
        }

        private readonly HashSet<string> constructionCommodities;

        private readonly IManageJournalEvents journalManager;
        private readonly ODEliteTrackerDatabaseProvider databaseProvider;
        /// <summary>
        /// Views can read these while the journals are being read on another thread. Changes and reads from outside
        /// are locked, and views get copies
        /// </summary>
        private readonly Lock dataLock = new();
        private readonly Dictionary<Tuple<ulong, ulong>, ConstructionDepot> depots = [];
        private readonly Dictionary<ulong, CommanderSystem> commanderSystems = [];
        private HashSet<Tuple<ulong, ulong>> inactiveDepots = [];
        private HashSet<Tuple<ulong, ulong>> shoppingListDepots = [];
        private readonly Dictionary<string, ulong> constructionTotals = [];
        private readonly List<ConstructionDelivery> constructionDeliveries = [];
        private readonly HashSet<ulong> carrierMarketIDs = [];
        //When the colonisation events were Added to the game
        private readonly DateTime colonisationEventUpdate = new(2025, 4, 7);
        private List<ColonisationRouteSystem> routeSystems = [];
        private StarSystem? currentSystem;
        private string CurrentStationName = "Unknown";
        private ulong dockedMarketID;

        public override string StoreName => "Colonisation";
        public IEnumerable<ConstructionDepot> Depots
        {
            get
            {
                lock (dataLock)
                    return [.. depots.Values.OrderBy(x => x.SystemName)];
            }
        }
        public HashSet<Tuple<ulong, ulong>> ShoppingList => shoppingListDepots;
        public IEnumerable<CommanderSystem> CommanderSystems
        {
            get
            {
                lock (dataLock)
                    return [.. commanderSystems.Values.OrderBy(x => x.SystemName)];
            }
        }
        public Dictionary<string, ulong> ConstructionTotals
        {
            get
            {
                lock (dataLock)
                    return new(constructionTotals);
            }
        }

        /// <summary>
        /// Tonnage delivered per system since the given UTC time, split into depots and carriers
        /// </summary>
        public IEnumerable<ConstructionDeliveryTotal> GetDeliveryTotals(DateTime sinceUtc)
        {
            List<ConstructionDelivery> deliveries;
            lock (dataLock)
                deliveries = [.. constructionDeliveries.Where(x => x.TimeUtc >= sinceUtc)];

            return deliveries.GroupBy(x => x.SystemName)
                             .Select(g => new ConstructionDeliveryTotal(g.Key,
                                                                        g.Where(x => x.ToCarrier == false).Aggregate(0UL, (sum, x) => sum + x.Amount),
                                                                        g.Where(x => x.ToCarrier).Aggregate(0UL, (sum, x) => sum + x.Amount)))
                             .OrderBy(x => x.SystemName);
        }

        public IEnumerable<ColonisationRouteSystem> RouteSystems => routeSystems.OrderBy(x => x.HopNumber);
        public ulong LastDockedDepotID { get; private set; }
        /// <summary>
        /// Market IDs of finished depots get reused in other systems, so the ID alone doesn't identify a depot
        /// </summary>
        public ulong LastDockedDepotSystemAddress { get; private set; }

        public ODEventHandler<ConstructionDepot> NewDepot = new();
        public ODEventHandler<ConstructionDepot> DepotUpdated = new();
        public ODEventHandler<CommanderSystem> NewCommanderSystem = new();
        public ODEventHandler<CommanderSystem> ReleaseCommanderSystem = new();
        public ODEventHandler<bool> ShoppingListUpdated = new();
        public ODEventHandler DeliveriesUpdated = new();
        private int currentCommanderId;
        public override void ClearData()
        {
            routeSystems.Clear();
            lock (dataLock)
            {
                depots.Clear();
                commanderSystems.Clear();
                constructionDeliveries.Clear();
            }
            carrierMarketIDs.Clear();
            inactiveDepots.Clear();
            shoppingListDepots.Clear();
            CurrentStationName = "Unknown";
            IsLive = false;
        }

        public override void Dispose()
        {
            this.journalManager.UnregisterLogProcessor(this);
        }

        public override void RunBeforeParsingHistory(int currentCmdrId)
        {
            inactiveDepots = databaseProvider.GetInactiveDepots();
            shoppingListDepots = databaseProvider.GetDepotShoppingList();
            lock (dataLock)
            {
                constructionTotals.Clear();
                constructionDeliveries.Clear();
            }
            carrierMarketIDs.Clear();
            currentCommanderId = currentCmdrId;
        }

        public override void RunAfterParsingHistory()
        {
            routeSystems = databaseProvider.GetColonisationRoute(currentCommanderId);
            base.RunAfterParsingHistory();
        }

        public override DateTime GetJournalAge(DateTime defaultAge)
        {
            var ret = defaultAge > colonisationEventUpdate ? defaultAge : colonisationEventUpdate;

            return ret;
        }

        private void TriggerNewCommanderSystemIfLive(CommanderSystem newClaim)
        {
            if (IsLive)
            {
                NewCommanderSystem?.Invoke(this, newClaim);
            }
        }

        private void TriggerDeliveriesUpdatedIfLive()
        {
            if (IsLive)
            {
                DeliveriesUpdated?.Invoke(this, EventArgs.Empty);
            }
        }
    }
}