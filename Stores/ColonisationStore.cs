using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Database;
using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;
using System.Collections.ObjectModel;

namespace ODEliteTracker.Stores
{
    public sealed class ColonisationStore : LogProcessorBase
    {
        public ColonisationStore(IManageJournalEvents journalManager, IODDatabaseProvider databaseProvider)
        {
            this.journalManager = journalManager;
            this.databaseProvider = (ODEliteTrackerDatabaseProvider)databaseProvider;
            this.journalManager.RegisterLogProcessor(this);
        }

        private readonly IManageJournalEvents journalManager;
        private readonly ODEliteTrackerDatabaseProvider databaseProvider;
        private readonly Dictionary<Tuple<ulong, ulong>, ConstructionDepot> depots = [];
        private readonly Dictionary<ulong, CommanderSystem> commanderSystems = [];
        private HashSet<Tuple<ulong, ulong>> inactiveDepots = [];
        private HashSet<Tuple<ulong, ulong>> shoppingListDepots = [];
        private readonly Dictionary<string, ulong> constructionTotals = [];
        //When the colonisation events were Added to the game
        private readonly DateTime colonisationEventUpdate = new(2025, 4, 7);
        private List<ColonisationRouteSystem> routeSystems = [];
        private StarSystem? currentSystem;
        private string CurrentStationName = "Unknown";

        public override string StoreName => "Colonisation";
        public IEnumerable<ConstructionDepot> Depots => depots.Values.OrderBy(x => x.SystemName);
        public HashSet<Tuple<ulong, ulong>> ShoppingList => shoppingListDepots;
        public IEnumerable<CommanderSystem> CommanderSystems => commanderSystems.Values.OrderBy(x => x.SystemName);
        public Dictionary<string, ulong> ConstructionTotals => constructionTotals;
        public IEnumerable<ColonisationRouteSystem> RouteSystems => routeSystems.OrderBy(x => x.HopNumber);
        public ulong LastDockedDepotID { get; private set; }
        /// <summary>
        /// Market IDs of finished depots get reused in other systems, so the ID alone doesn't identify a depot
        /// </summary>
        public ulong LastDockedDepotSystemAddress { get; private set; }
        public override Dictionary<JournalTypeEnum, bool> EventsToParse
        {
            get => new()
            {
                { JournalTypeEnum.Location,true},
                { JournalTypeEnum.FSDJump, true},
                { JournalTypeEnum.CarrierJump, true},
                { JournalTypeEnum.ColonisationBeaconDeployed, true},
                { JournalTypeEnum.ColonisationConstructionDepot, true},
                { JournalTypeEnum.ColonisationContribution, true},
                { JournalTypeEnum.ColonisationSystemClaim, true},
                { JournalTypeEnum.ColonisationSystemClaimRelease, true},
                { JournalTypeEnum.Docked, true},
                { JournalTypeEnum.Undocked, true},
            };
        }

        public ODEventHandler<ConstructionDepot> NewDepot = new();
        public ODEventHandler<ConstructionDepot> DepotUpdated = new();
        public ODEventHandler<CommanderSystem> NewCommanderSystem = new();
        public ODEventHandler<CommanderSystem> ReleaseCommanderSystem = new();
        public ODEventHandler<bool> ShoppingListUpdated = new();
        private int currentCommanderId;
        public override void ClearData()
        {
            routeSystems.Clear();
            depots.Clear();
            commanderSystems.Clear();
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
            constructionTotals.Clear();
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

        public override void ParseJournalEvent(JournalEntry evt)
        {
            if (EventsToParse.ContainsKey(evt.EventType) == false)
                return;

            switch (evt.EventData)
            {
                case LocationEvent.LocationEventArgs location:
                    currentSystem = new(location);
                    if (location.Docked)
                        ActivateDepotOnDocking(location.MarketID, location.SystemAddress);
                    break;
                case FSDJumpEvent.FSDJumpEventArgs fsdJump:
                    currentSystem = new(fsdJump);
                    break;
                case CarrierJumpEvent.CarrierJumpEventArgs carrierJump:
                    currentSystem = new(carrierJump);
                    break;
                case ColonisationBeaconDeployedEvent.ColonisationBeaconDeployedEventArgs:
                    if (currentSystem == null)
                        break;
                    if (commanderSystems.ContainsKey(currentSystem.Address) == false)
                    {
                        var newClaim = new CommanderSystem(currentSystem.Address, currentSystem.Name);
                        commanderSystems.TryAdd(currentSystem.Address, newClaim);
                        TriggerNewCommanderSystemIfLive(newClaim);
                    }
                    break;
                case ColonisationSystemClaimEvent.ColonisationSystemClaimEventArgs colonisationSystemClaim:
                    if (commanderSystems.ContainsKey(colonisationSystemClaim.SystemAddress) == false)
                    {
                        var newClaim = new CommanderSystem(colonisationSystemClaim.SystemAddress, colonisationSystemClaim.StarSystem);
                        commanderSystems.TryAdd(colonisationSystemClaim.SystemAddress, newClaim);
                        TriggerNewCommanderSystemIfLive(newClaim);
                    }
                    break;
                case ColonisationSystemClaimReleaseEvent.ColonisationSystemClaimReleaseEventArgs colonisationSystemClaimRelease:
                    if (commanderSystems.TryGetValue(colonisationSystemClaimRelease.SystemAddress, out var system))
                    {
                        commanderSystems.Remove(colonisationSystemClaimRelease.SystemAddress);
                        if (IsLive)
                            ReleaseCommanderSystem?.Invoke(this, system);
                    }
                    break;
                case ColonisationConstructionDepotEvent.ColonisationConstructionDepotEventArgs depot:
                    if (currentSystem == null)
                        break;

                    LastDockedDepotID = depot.MarketID;
                    LastDockedDepotSystemAddress = currentSystem.Address;
                    var key = Tuple.Create(depot.MarketID, currentSystem.Address);
                    if (depots.TryGetValue(key, out ConstructionDepot? value))
                    {
                        if (value.Update(depot, currentSystem, CurrentStationName))
                        {
                            ActivateDepotIfLive(value);
                            TriggerDepotUpdateIfLive(value);
                        }
                        break;
                    }
                    var newDepot = new ConstructionDepot(depot, currentSystem, CurrentStationName, inactiveDepots.Contains(key));
                    if (depots.TryAdd(key, newDepot))
                    {
                        ActivateDepotIfLive(newDepot);
                        TriggerNewDepotIfLive(newDepot);
                    }
                    break;
                case ColonisationContributionEvent.ColonisationContributionEventArgs contribution:
                    if (currentSystem == null)
                        break;

                    ulong delivered = 0;

                    foreach (var item in contribution.Contributions)
                    {
                        delivered += item.Amount;
                    }
                    if (constructionTotals.ContainsKey(currentSystem.Name))
                    {
                        constructionTotals[currentSystem.Name] += delivered;
                        break;
                    }
                    constructionTotals.TryAdd(currentSystem.Name, delivered);
                    break;
                case DockedEvent.DockedEventArgs docked:
                    CurrentStationName = string.IsNullOrEmpty(docked.StationName_Localised) ? docked.StationName : docked.StationName_Localised;
                    ActivateDepotOnDocking(docked.MarketID, docked.SystemAddress);
                    break;
                case UndockedEvent.UndockedEventArgs:
                    CurrentStationName = string.Empty;
                    break;
            }
        }

        /// <summary>
        /// Docking at an unfinished depot means it was set inactive by mistake.
        /// Done on docking as the depot event repeats while docked, which would undo setting it inactive
        /// </summary>
        private void ActivateDepotOnDocking(ulong marketID, ulong systemAddress)
        {
            if (depots.TryGetValue(Tuple.Create(marketID, systemAddress), out var depot) && ActivateDepotIfLive(depot))
                TriggerDepotUpdateIfLive(depot);
        }

        private bool ActivateDepotIfLive(ConstructionDepot depot)
        {
            //Only when live, or reading old journals would undo every depot set inactive
            if (IsLive == false || depot.Inactive == false || depot.Complete || depot.Progress >= 1)
                return false;

            depot.Inactive = false;
            databaseProvider.RemoveInactiveDepot(depot.MarketID, depot.SystemAddress);
            inactiveDepots = databaseProvider.GetInactiveDepots();
            return true;
        }

        private void TriggerNewCommanderSystemIfLive(CommanderSystem newClaim)
        {
            if (IsLive)
            {
                NewCommanderSystem?.Invoke(this, newClaim);
            }
        }

        private void TriggerDepotUpdateIfLive(ConstructionDepot value)
        {
            if (IsLive)
            {
                DepotUpdated?.Invoke(this, value);
            }
        }

        private void TriggerNewDepotIfLive(ConstructionDepot newDepot)
        {
            if (IsLive)
            {
                NewDepot?.Invoke(this, newDepot);
            }
        }

        internal void SetDepotActiveState(ConstructionDepotVM vM)
        {
            SetDepot(vM);
            inactiveDepots = databaseProvider.GetInactiveDepots();

            if (depots.TryGetValue(Tuple.Create(vM.MarketID, vM.SystemAddress), out var depot))
            {
                depot.Inactive = vM.Inactive;
            }
        }

        private void SetDepot(ConstructionDepotVM vM)
        {
            if (vM.Inactive)
            {
                databaseProvider.AddInactiveDepot(vM.MarketID, vM.SystemAddress, vM.StationName);
                return;
            }

            databaseProvider.RemoveInactiveDepot(vM.MarketID, vM.SystemAddress);
        }

        internal bool SetDepotShoppingState(ConstructionDepotVM vM)
        {
            var tuple = Tuple.Create(vM.MarketID, vM.SystemAddress);
            var add = !shoppingListDepots.Contains(tuple);
            SetDepotShopping(vM, add);
            shoppingListDepots = databaseProvider.GetDepotShoppingList();
            ShoppingListUpdated?.Invoke(this, add);
            return add;
        }

        private void SetDepotShopping(ConstructionDepotVM vM, bool add)
        {
            if (add)
            {
                databaseProvider.AddShoppingListDepot(vM.MarketID, vM.SystemAddress, vM.StationName);
                return;
            }

            databaseProvider.RemoveShoppingListDepot(vM.MarketID, vM.SystemAddress);
        }

        internal void SaveColonisationRotue(ObservableCollection<ColonisationRouteSystemVM> routeSystems, ColonisationRouteSystemVM? targetSystem)
        {
            List<ColonisationRouteSystem> systems = [];

            systems.AddRange(routeSystems.Select(x => new ColonisationRouteSystem(x)));

            if (targetSystem != null && systems.FirstOrDefault(x => x.SystemAddress == targetSystem.SystemAddress) == null)
            {
                systems.Add(new(targetSystem) { HopNumber = -1 });
            }

            databaseProvider.SaveColonitationRoute(systems, currentCommanderId);

            this.routeSystems = databaseProvider.GetColonisationRoute(currentCommanderId);
        }

        internal void ImportCommandersColonisationRoute(int id)
        {
            routeSystems = databaseProvider.GetColonisationRoute(id);
        }
    }
}