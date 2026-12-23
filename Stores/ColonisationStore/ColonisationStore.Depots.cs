using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;

namespace ODEliteTracker.Stores
{
    public sealed partial class ColonisationStore
    {
        /// <summary>
        /// Docking at an unfinished depot means it was set inactive by mistake.
        /// Only a Construction station state marks it unfinished: a completed port's last depot event can still show
        /// progress below 1 (the game stops sending them), so the store can't tell it's done from that alone.
        /// Done on docking as the depot event repeats while docked, which would undo setting it inactive
        /// </summary>
        private void ActivateDepotOnDocking(ulong marketID, ulong systemAddress, bool underConstruction)
        {
            if (underConstruction == false)
                return;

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

            ConstructionDepot? depot;
            lock (dataLock)
                depots.TryGetValue(Tuple.Create(vM.MarketID, vM.SystemAddress), out depot);
            if (depot is not null)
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
    }
}
