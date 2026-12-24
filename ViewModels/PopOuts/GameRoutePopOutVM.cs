using ODEliteTracker.Controls;
using System.Windows.Media;
using ODEliteTracker.Localisation;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using ODMVVM.SharedInstance;

namespace ODEliteTracker.ViewModels.PopOuts
{
    public sealed class GameRoutePopOutVM : PopOutViewModel
    {
        private readonly InstanceLease<ExplorationViewContainer> containerLease;

        public GameRoutePopOutVM(ISharedInstancePool pool)
        {
            containerLease = pool.Acquire<ExplorationViewContainer>();
            ViewContainer = containerLease.Instance;
            ViewContainer.Initialise();
        }

        protected override void Dispose()
        {
            containerLease.Dispose();
        }

        public override string Name => Loc.Get("Game Route Overlay");
        public override bool IsLive => ViewContainer.IsLive;
        public override ImageSource TitleBarIcon { get; } = AppIcons.ToImage(AppIcons.Route);

        public ExplorationViewContainer ViewContainer { get; }
    }
}