using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.Colonisation.Builds;
using ODEliteTracker.Models.Market;
using ODEliteTracker.Stores;
using ODMVVM.Events;
using ODMVVM.Extensions;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;

namespace ODEliteTracker.ViewModels.ModelViews.Colonisation
{
    /// <summary>
    /// Builds the construction depots and shopping list, and keeps their carrier stock, market stock and purchases up to date.
    /// Shared by the colonisation view, colonisation overlay and shopping list overlay
    /// </summary>
    public sealed class ColonisationDepotsContainer : ODObservableObject, ISharedInstance
    {
        private readonly ColonisationStore colonisationStore;
        private readonly SharedDataStore sharedData;
        private readonly FleetCarrierDataStore fcDataStore;
        private readonly BuildStatsHelper buildStatsHelper;

        public ColonisationDepotsContainer(ColonisationStore colonisationStore,
                                           SharedDataStore sharedData,
                                           FleetCarrierDataStore fcDataStore,
                                           BuildStatsHelper buildStatsHelper)
        {
            this.colonisationStore = colonisationStore;
            this.sharedData = sharedData;
            this.fcDataStore = fcDataStore;
            this.buildStatsHelper = buildStatsHelper;

            this.colonisationStore.StoreLive += OnStoreLive;
            this.colonisationStore.NewDepot += OnNewDepot;
            this.colonisationStore.DepotUpdated += OnDepotUpdated;
            this.colonisationStore.ShoppingListUpdated += OnShoppingListUpdated;

            this.sharedData.StoreLive += OnSharedDataLive;
            this.sharedData.MarketEvent += OnMarketEvent;
            this.sharedData.PurchasesUpdated += OnPurchasesUpdated;

            this.fcDataStore.StoreLive += OnFcStoreLive;
            this.fcDataStore.SwitchableCarrierStockUpdated += OnCarrierStockUpdated;

            if (this.colonisationStore.IsLive)
                OnStoreLive(this.colonisationStore, true);
        }

        public void Dispose()
        {
            colonisationStore.StoreLive -= OnStoreLive;
            colonisationStore.NewDepot -= OnNewDepot;
            colonisationStore.DepotUpdated -= OnDepotUpdated;
            colonisationStore.ShoppingListUpdated -= OnShoppingListUpdated;

            sharedData.StoreLive -= OnSharedDataLive;
            sharedData.MarketEvent -= OnMarketEvent;
            sharedData.PurchasesUpdated -= OnPurchasesUpdated;

            fcDataStore.StoreLive -= OnFcStoreLive;
            fcDataStore.SwitchableCarrierStockUpdated -= OnCarrierStockUpdated;
        }

        public bool SharedIsLive => colonisationStore.IsLive;
        public ODEventHandler<bool> SharedInstanceLive { get; } = new();

        /// <summary>
        /// Fired when depots are added, finished, or set active or inactive
        /// </summary>
        public ODEventHandler DepotsChanged { get; } = new();

        /// <summary>
        /// Fired after DepotsChanged with the new depot
        /// </summary>
        public ODEventHandler<ConstructionDepotVM> DepotAdded { get; } = new();

        /// <summary>
        /// Fired once the depot, and the shopping list if it is on it, have been updated
        /// </summary>
        public ODEventHandler<ConstructionDepotVM> DepotUpdated { get; } = new();

        /// <summary>
        /// Fired when the shopping list has been rebuilt
        /// </summary>
        public ODEventHandler ShoppingListUpdated { get; } = new();

        /// <summary>
        /// Every depot, including inactive and finished ones
        /// </summary>
        public ObservableCollection<ConstructionDepotVM> Depots { get; } = [];
        public ColonisationShoppingList ShoppingList { get; } = new();

        public void ToggleActive(ConstructionDepotVM depot)
        {
            depot.Inactive = !depot.Inactive;
            colonisationStore.SetDepotActiveState(depot);

            //Inactive depots can't be on the shopping list
            if (depot.Inactive && IsOnShoppingList(depot))
                ToggleShoppingList(depot);

            DepotsChanged.Invoke(this, EventArgs.Empty);
        }

        public void ToggleShoppingList(ConstructionDepotVM depot)
        {
            //The store fires ShoppingListUpdated, which rebuilds the list
            colonisationStore.SetDepotShoppingState(depot);
        }

        private bool IsOnShoppingList(ConstructionDepotVM depot)
        {
            return colonisationStore.ShoppingList.Contains(Tuple.Create(depot.MarketID, depot.SystemAddress));
        }

        private ConstructionDepotVM? FindDepot(ConstructionDepot depot)
        {
            return Depots.FirstOrDefault(x => x.MarketID == depot.MarketID && x.SystemAddress == depot.SystemAddress);
        }

        private ConstructionDepotVM AddDepot(ConstructionDepot depot)
        {
            var newDepot = new ConstructionDepotVM(depot, buildStatsHelper);
            Depots.AddItem(newDepot);
            return newDepot;
        }

        #region Store events
        private void OnStoreLive(object? sender, bool e)
        {
            if (e)
            {
                Depots.ClearCollection();

                foreach (var depot in colonisationStore.Depots)
                {
                    if (depot.Progress >= 1)
                        depot.Inactive = true;

                    AddDepot(depot);
                }

                UpdateStock(Depots);
                BuildShoppingList();
                DepotsChanged.Invoke(this, EventArgs.Empty);
            }

            SharedInstanceLive.Invoke(this, e);
        }

        private void OnNewDepot(object? sender, ConstructionDepot e)
        {
            if (FindDepot(e) != null)
                return;

            var newDepot = AddDepot(e);
            UpdateStock([newDepot]);

            if (IsOnShoppingList(newDepot))
                BuildShoppingList();

            DepotsChanged.Invoke(this, EventArgs.Empty);
            DepotAdded.Invoke(this, newDepot);
        }

        private void OnDepotUpdated(object? sender, ConstructionDepot e)
        {
            var known = FindDepot(e);

            //Must be new or one we missed?
            if (known == null)
            {
                OnNewDepot(sender, e);
                return;
            }

            var wasInactive = known.Inactive;
            var wasComplete = known.Complete;

            known.Update(e);

            //The store makes an inactive depot active again when docking at it
            known.Inactive = e.Inactive || e.Complete;

            //The update may have added resources
            UpdateStock([known]);

            if (IsOnShoppingList(known))
                BuildShoppingList();

            if (wasInactive != known.Inactive || wasComplete != known.Complete)
                DepotsChanged.Invoke(this, EventArgs.Empty);

            DepotUpdated.Invoke(this, known);
        }

        private void OnShoppingListUpdated(object? sender, bool e)
        {
            BuildShoppingList();
        }

        private void OnSharedDataLive(object? sender, bool e)
        {
            if (e == false)
                return;

            OnMarketEvent(sender, sharedData.CurrentMarket);
            UpdatePurchases(Depots);
            ShoppingList.UpdateMostRecentPurchase(sharedData.MarketPurchases);
        }

        private void OnMarketEvent(object? sender, StationMarket? e)
        {
            UpdateMarketStock(Depots.SelectMany(x => x.Resources));
            UpdateMarketStock(ShoppingList.Resources);
        }

        private void OnPurchasesUpdated(object? sender, CommodityPurchase e)
        {
            UpdatePurchases(Depots);
            ShoppingList.UpdateMostRecentPurchase(sharedData.MarketPurchases);
        }

        private void OnFcStoreLive(object? sender, bool e)
        {
            if (e && fcDataStore.SwitchableCarrierData is { } carrier)
                OnCarrierStockUpdated(sender, carrier);
        }

        private void OnCarrierStockUpdated(object? sender, Models.FleetCarrier.FleetCarrier e)
        {
            UpdateCarrierStock(Depots, e);
            ShoppingList.UpdateCarrierStock(e);
        }
        #endregion

        private void BuildShoppingList()
        {
            ShoppingList.AddDepots([.. Depots.Where(IsOnShoppingList)], fcDataStore.SwitchableCarrierData, sharedData.MarketPurchases);
            UpdateMarketStock(ShoppingList.Resources);
            ShoppingListUpdated.Invoke(this, EventArgs.Empty);
        }

        private void UpdateStock(IReadOnlyCollection<ConstructionDepotVM> depots)
        {
            UpdateMarketStock(depots.SelectMany(x => x.Resources));
            UpdatePurchases(depots);

            if (fcDataStore.SwitchableCarrierData is { } carrier)
                UpdateCarrierStock(depots, carrier);
        }

        private void UpdatePurchases(IEnumerable<ConstructionDepotVM> depots)
        {
            foreach (var depot in depots)
            {
                depot.UpdateMostRecentPurchase(sharedData.MarketPurchases);
            }
        }

        private void UpdateMarketStock(IEnumerable<ConstructionResourceVM> resources)
        {
            Dictionary<string, long> stock = [];

            foreach (var item in sharedData.CurrentMarket?.ItemsForSale ?? [])
            {
                stock.TryAdd(item.Name, item.Stock);
            }

            foreach (var resource in resources)
            {
                resource.UpdateMarketStock(stock.GetValueOrDefault(resource.FDEVName));
            }
        }

        private static void UpdateCarrierStock(IEnumerable<ConstructionDepotVM> depots, Models.FleetCarrier.FleetCarrier carrier)
        {
            Dictionary<string, long> stock = new(StringComparer.OrdinalIgnoreCase);

            foreach (var item in carrier.Stock)
            {
                if (item.Stolen == false)
                    stock.TryAdd(item.FdevName, item.StockCount);
            }

            foreach (var resource in depots.SelectMany(x => x.Resources))
            {
                resource.SetCarrierStock(stock.GetValueOrDefault(resource.FDEVName));
            }
        }
    }
}
