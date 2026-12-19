using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Massacre;
using ODMVVM.SharedInstance;
using System.Collections.ObjectModel;

namespace ODEliteTracker.ViewModels.PopOuts
{
    public sealed class MassacrePopOutViewModel : PopOutViewModel
    {
        public MassacrePopOutViewModel(MassacreMissionStore missionStore, ISharedInstancePool pool)
        {
            this.massacreStore = missionStore;

            stacksLease = pool.Acquire<MassacreStacksContainer>();

            this.massacreStore.StoreLive += OnStoreLive;

            if (massacreStore.IsLive)
                OnStoreLive(null, true);
        }

        protected override void Dispose()
        {
            massacreStore.StoreLive -= OnStoreLive;
            stacksLease.Dispose();
        }

        private readonly MassacreMissionStore massacreStore;
        private readonly InstanceLease<MassacreStacksContainer> stacksLease;

        public override string Name => "Massacre Overlay";
        public override bool IsLive => massacreStore.IsLive;
        public override Uri TitleBarIcon => new("/Assets/Icons/assassin.png", UriKind.Relative);

        public ObservableCollection<FactionStackVM> FactionStacks => stacksLease.Instance.FactionStacks;

        private void OnStoreLive(object? sender, bool e)
        {
            if (e)
            {
                OnModelLive();
            }
        }
    }
}