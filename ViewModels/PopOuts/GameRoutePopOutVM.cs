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

        public override string Name => "Game Route Overlay";
        public override bool IsLive => ViewContainer.IsLive;
        public override Uri TitleBarIcon => new("/Assets/Exploration/RouteBtn.png", UriKind.Relative);

        public ExplorationViewContainer ViewContainer { get; }
    }
}
