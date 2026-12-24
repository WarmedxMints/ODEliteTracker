using ODEliteTracker.Localisation;
using ODEliteTracker.Models.FleetCarrier;
using ODEliteTracker.Models.Missions;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Models.Ship;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews;
using ODEliteTracker.ViewModels.ModelViews.Trade;
using ODMVVM.Extensions;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;

namespace ODEliteTracker.ViewModels
{
    public sealed class TradeMissionViewModel : ODViewModel
    {
        public override string ToString()
        {
            return Loc.Get("Trade Mission Tracker");
        }

        public TradeMissionViewModel(TradeMissionStore missionStore, SharedDataStore sharedDatastore, SettingsStore settings, FleetCarrierDataStore fcDataStore, ISharedInstancePool pool)
        {
            this.missionStore = missionStore;
            this.sharedData = sharedDatastore;
            this.settings = settings;
            this.fcDataStore = fcDataStore;
            //Leased before subscribing to the store so the missions are built when we are told it is live
            missionsLease = pool.Acquire<TradeMissionsContainer>();
            MissionsContainer.MissionsUpdated.Subscribe(OnMissionsUpdated);
            this.missionStore.StoreLive += OnStoreLive;
            this.sharedData.ShipChangedEvent += OnShipChanged;
            this.sharedData.ShipCargoUpdatedEvent += OnCargoUpdated;

            //Timer to update expiry time every minute
            expiryTimeUpdateTimer = new Timer(OnUpdateTimes, null, 0, 60000);

            if (this.missionStore.IsLive)
            {
                OnStoreLive(null, true);
            }

            this.fcDataStore.SwitchableCarrierStockUpdated += OnCarrierStockUpdated;
            this.fcDataStore.StoreLive += OnFcStoreLive;

            if (fcDataStore.IsLive)
            {
                OnFcStoreLive(null, true);
            }
        }

        private readonly TradeMissionStore missionStore;
        private readonly SharedDataStore sharedData;
        private readonly SettingsStore settings;
        private readonly FleetCarrierDataStore fcDataStore;
        private readonly Timer expiryTimeUpdateTimer;
        private readonly InstanceLease<TradeMissionsContainer> missionsLease;
        private TradeMissionsContainer MissionsContainer => missionsLease.Instance;

        public override bool IsLive => missionStore.IsLive;
        public GridSize ActiveMissionsGridSize => settings.TradeSettings.ActiveMissionsGridSize;

        /// <summary>
        /// The squadron boost settings, shared with the mission lists and the boost button
        /// </summary>
        public MissionBoostSettings MissionBoost => settings.MissionBoostSettings;
        public IEnumerable<TradeMissionVM> ActiveMissions => MissionsContainer.ActiveMissions;
        public IEnumerable<TradeMissionVM> CompletedMissions { get; private set; } = [];
        public ObservableCollection<StationTradeStackVM> StationStacks { get; private set; } = [];
        public CommodityTradeStackVM? CommodityTradeStack => MissionsContainer.CommodityTradeStack;

        private ShipInfoVM? currentShip;
        public ShipInfoVM? CurrentShip
        {
            get => currentShip;
            set
            {
                currentShip = value;
                OnPropertyChanged(nameof(CurrentShip));
            }
        }

        private void OnStoreLive(object? sender, bool e)
        {
            if (e)
            {
                if (sharedData.IsLive)
                {
                    if (sharedData.CurrentShipInfo != null)
                        OnShipChanged(null, sharedData.CurrentShipInfo);
                    if (sharedData.CurrentShipCargo != null)
                        OnCargoUpdated(null, sharedData.CurrentShipInfo);
                }

                OnMissionsUpdated(null, EventArgs.Empty);
                OnModelLive(true);
            }
        }

        private void OnShipChanged(object? sender, ShipInfo? e)
        {
            CurrentShip = e == null ? null : new(e);
        }

        private void OnCargoUpdated(object? sender, ShipInfo? e)
        {
            if (e == null)
                return;

            if (CurrentShip?.ShipInfo != e)
            {
                OnShipChanged(sender, e);
            }
            CurrentShip?.OnCargoUpdated(e.Cargo);
        }

        private void OnMissionsUpdated(object? sender, EventArgs e)
        {
            CompletedMissions = [.. MissionsContainer.Missions.Where(x => x.CurrentState == MissionState.Completed).OrderByDescending(x => x.CompletionTime)];
            OnPropertyChanged(nameof(ActiveMissions));
            OnPropertyChanged(nameof(CompletedMissions));

            StationStacks.ClearCollection();

            var stations = ActiveMissions.OrderBy(x => x.OriginSystemName).ThenBy(x => x.OriginStationName).GroupBy(x => new { x.OriginSystemName, x.OriginStationName });

            foreach (var station in stations)
            {
                var stack = new StationTradeStackVM(station);

                StationStacks.AddItem(stack);
            }

            OnPropertyChanged(nameof(CommodityTradeStack));

            //The commodity stacks are new so need the carrier stock adding again
            OnFcStoreLive(null, fcDataStore.IsLive);
        }

        private void OnUpdateTimes(object? state)
        {
            foreach (var mission in ActiveMissions)
            {
                mission.UpdateExpiryTime();
            }
        }

        public override void Dispose()
        {
            missionStore.StoreLive -= OnStoreLive;
            MissionsContainer.MissionsUpdated.Unsubscribe(OnMissionsUpdated);
            sharedData.ShipChangedEvent -= OnShipChanged;
            sharedData.ShipCargoUpdatedEvent -= OnCargoUpdated;
            fcDataStore.SwitchableCarrierStockUpdated -= OnCarrierStockUpdated;
            fcDataStore.StoreLive -= OnFcStoreLive;
            expiryTimeUpdateTimer.Dispose();
            missionsLease.Dispose();
        }

        private void OnFcStoreLive(object? sender, bool e)
        {
            if (e && fcDataStore.SwitchableCarrierData != null)
            {
                OnCarrierStockUpdated(sender, fcDataStore.SwitchableCarrierData);
            }
        }

        private void OnCarrierStockUpdated(object? sender, FleetCarrier e)
        {
            if (CommodityTradeStack == null)
                return;

            //Every stack is set, as this carrier may not have something that the last one did
            foreach (var stack in CommodityTradeStack.Stacks)
            {
                var stock = e.Stock.FirstOrDefault(x => x.Stolen == false && string.Equals(x.FdevName, stack.FdevCommodity, StringComparison.OrdinalIgnoreCase))?.StockCount ?? 0;

                stack.CarrierStockInt = stock;
                stack.CarrierDiffInt = stock == 0 ? 0 : stock - stack.CommodityCountInt;
            }
        }
    }
}