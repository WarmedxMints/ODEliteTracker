using ODEliteTracker.Controls;
using System.Windows.Media;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Ship;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews;
using ODEliteTracker.ViewModels.ModelViews.Mining;
using ODMVVM.SharedInstance;

namespace ODEliteTracker.ViewModels.PopOuts
{
    public sealed class MiningTablePopOut : PopOutViewModel
    {
        private readonly MiningDataStore miningData;
        private readonly SharedDataStore sharedData;
        private readonly InstanceLease<MiningCurrentSessionContainer> sessionLease;

        public MiningTablePopOut(MiningDataStore miningData, SharedDataStore sharedData, ISharedInstancePool pool)
        {
            this.miningData = miningData;
            this.sharedData = sharedData;

            sessionLease = pool.Acquire<MiningCurrentSessionContainer>();

            this.miningData.StoreLive += OnStoreLive;

            this.sharedData.ShipChangedEvent += OnShipChanged;
            this.sharedData.ShipCargoUpdatedEvent += OnCargoUpdated;

            if (this.miningData.IsLive)
                OnStoreLive(this.miningData, true);
        }

        protected override void Dispose()
        {
            this.miningData.StoreLive -= OnStoreLive;
            this.sharedData.ShipChangedEvent -= OnShipChanged;
            this.sharedData.ShipCargoUpdatedEvent -= OnCargoUpdated;
            sessionLease.Dispose();
        }

        public override string Name => Loc.Get("Mining Table");

        public override bool IsLive => miningData.IsLive;

        public override ImageSource TitleBarIcon { get; } = AppIcons.ToImage(AppIcons.Mining);

        public MiningCurrentSessionContainer CurrentContainer => sessionLease.Instance;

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

        public string LimpetCount
        {
            get
            {
                var limpets = currentShip?.ShipCargo.Where(x => string.Equals(x.Name, "Limpet")).FirstOrDefault();

                var count = limpets == null ? 0 : limpets.Count;

                return Loc.Format($"Limpets Left : {count:N0}");
            }
        }

        private void OnStoreLive(object? sender, bool e)
        {
            if (e)
            {
                OnShipChanged(sharedData, sharedData.CurrentShipInfo);
                OnCargoUpdated(sharedData, sharedData.CurrentShipInfo);
            }
            OnModelLive();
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
            CurrentShip?.OnCargoUpdated(e.Cargo, "Limpet");
            OnPropertyChanged(nameof(LimpetCount));
        }
    }
}