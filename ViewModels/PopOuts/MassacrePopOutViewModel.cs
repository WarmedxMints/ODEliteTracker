using ODEliteTracker.Controls;
using System.Windows.Media;
using ODEliteTracker.Localisation;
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

        public override string Name => Loc.Get("Massacre Overlay");
        public override bool IsLive => massacreStore.IsLive;
        public override ImageSource TitleBarIcon { get; } = AppIcons.ToImage(AppIcons.Massacre);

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