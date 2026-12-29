using ODEliteTracker.Localisation;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Spansh;
using ODMVVM.Commands;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels
{
    public sealed class SpanshViewModel : ODViewModel
    {
        public override string ToString()
        {
            return Loc.Get("Spansh Route Parser");
        }

        public ICommand OpenPopOut { get; }
        public ICommand OpenShipEditorCommand { get; }
        public SpanshViewModel(SpanshRouteStore spanshStore,
                               ISharedInstancePool pool,
                               SpanshAPIController apiController,
                               PopOutService popOutService,
                               BuildLinkService buildLinks,
                               SettingsStore settings)
        {
            this.spanshStore = spanshStore;
            routeControllerLease = pool.Acquire<SpanshRouteController>();
            ApiController = apiController;
            this.popOutService = popOutService;
            this.settings = settings;
            this.spanshStore.StoreLive += OnCSVStoreLive;

            OpenPopOut = new ODRelayCommand<Type>(OnOpenPopOut);
            OpenShipEditorCommand = new ODRelayCommand(_ => buildLinks.OpenShip(ApiController.SelectedShip!.ShipInfo), _ => ApiController.SelectedShip != null);

            if (this.spanshStore.IsLive)
                OnCSVStoreLive(this.spanshStore, true);
        }

        private void OnOpenPopOut(Type type)
        {
            popOutService.OpenPopOut(type, settings.SelectedCommanderID);
        }

        private void OnCSVStoreLive(object? sender, bool e)
        {
            OnModelLive(e);
        }

        public override void Dispose()
        {
            this.spanshStore.StoreLive -= OnCSVStoreLive;
            ApiController.SaveAPIData();
            routeControllerLease.Dispose();
        }

        private readonly SpanshRouteStore spanshStore;
        private readonly InstanceLease<SpanshRouteController> routeControllerLease;
        private readonly PopOutService popOutService;
        private readonly SettingsStore settings;

        public override bool IsLive => spanshStore.IsLive;

        public SpanshRouteController RouteController => routeControllerLease.Instance;

        public SpanshAPIController ApiController { get; }
    }
}