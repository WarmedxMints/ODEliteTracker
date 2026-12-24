using ODEliteTracker.Controls;
using System.Windows.Media;
using ODEliteTracker.Localisation;
using ODEliteTracker.Stores;
using ODMVVM.SharedInstance;

namespace ODEliteTracker.ViewModels.PopOuts
{
    public sealed class StraightLineToolPopOut : PopOutViewModel
    {
        public StraightLineToolPopOut(ColonisationStore colonisationStore, ISharedInstancePool pool)
        {
            plannerLease = pool.Acquire<ColonisationRoutePlannerViewModel>();
            this.colonisationStore = colonisationStore;
            this.colonisationStore.StoreLive += OnStoreLive;

            if (this.colonisationStore.IsLive)
            {
                OnStoreLive(null, true);
            }
        }

        private readonly InstanceLease<ColonisationRoutePlannerViewModel> plannerLease;
        private readonly ColonisationStore colonisationStore;

        public ColonisationRoutePlannerViewModel Planner => plannerLease.Instance;
        public override string Name => Loc.Get("Straight Line Tool Overlay");

        public override bool IsLive => colonisationStore.IsLive;

        public override ImageSource TitleBarIcon { get; } = AppIcons.ToImage(AppIcons.Colonisation);

        protected override void Dispose()
        {
            this.colonisationStore.StoreLive -= OnStoreLive;
            plannerLease.Dispose();
        }
        private void OnStoreLive(object? sender, bool e)
        {
            if (e)
            {
                OnModelLive();
            }
        }
    }
}