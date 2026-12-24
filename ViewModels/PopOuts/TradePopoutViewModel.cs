using ODEliteTracker.Controls;
using System.Windows.Media;
using ODEliteTracker.Localisation;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Trade;
using ODMVVM.SharedInstance;

namespace ODEliteTracker.ViewModels.PopOuts
{
    public sealed class TradePopoutViewModel : PopOutViewModel
    {
        public TradePopoutViewModel(TradeMissionStore missionStore, ISharedInstancePool pool)
        {
            this.missionStore = missionStore;

            missionsLease = pool.Acquire<TradeMissionsContainer>();
            missionsLease.Instance.MissionsUpdated.Subscribe(OnMissionsUpdated);

            this.missionStore.StoreLive += OnStoreLive;

            if (this.missionStore.IsLive)
                OnStoreLive(null, true);
        }

        protected override void Dispose()
        {
            this.missionStore.StoreLive -= OnStoreLive;
            missionsLease.Instance.MissionsUpdated.Unsubscribe(OnMissionsUpdated);
            missionsLease.Dispose();
        }

        private readonly TradeMissionStore missionStore;
        private readonly InstanceLease<TradeMissionsContainer> missionsLease;

        public override string Name => Loc.Get("Trade Overlay");
        public override bool IsLive => missionStore.IsLive;
        public override ImageSource TitleBarIcon { get; } = AppIcons.ToImage(AppIcons.Trade);

        public CommodityTradeStackVM? CommodityTradeStack => missionsLease.Instance.CommodityTradeStack;

        private void OnStoreLive(object? sender, bool e)
        {
            if (e)
            {
                OnModelLive();
            }
        }

        private void OnMissionsUpdated(object? sender, EventArgs e)
        {
            OnPropertyChanged(nameof(CommodityTradeStack));
        }
    }
}