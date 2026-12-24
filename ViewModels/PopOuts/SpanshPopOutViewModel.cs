using ODEliteTracker.Controls;
using System.Windows.Media;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Spansh;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Spansh;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.ComponentModel;

namespace ODEliteTracker.ViewModels.PopOuts
{
    public sealed class SpanshPopOutViewModel : PopOutViewModel
    {
        public SpanshPopOutViewModel(SpanshRouteStore spanshStore, ISharedInstancePool pool)
        {
            this.spanshStore = spanshStore;
            routeControllerLease = pool.Acquire<SpanshRouteController>();
            RouteController.PropertyChanged += OnRouteControllerPropertyChanged;

            this.spanshStore.StoreLive += OnSpanshStoreLive;

            if (this.spanshStore.IsLive)
                OnSpanshStoreLive(this.spanshStore, true);
        }

        protected override void Dispose()
        {
            this.spanshStore.StoreLive -= OnSpanshStoreLive;
            RouteController.PropertyChanged -= OnRouteControllerPropertyChanged;
            routeControllerLease.Dispose();
        }

        private readonly SpanshRouteStore spanshStore;
        private readonly InstanceLease<SpanshRouteController> routeControllerLease;
        public SpanshRouteController RouteController => routeControllerLease.Instance;
        public override string Name => Loc.Get("Spansh Overlay");

        public override bool IsLive => spanshStore.IsLive;

        public override ImageSource TitleBarIcon { get; } = AppIcons.ToImage(AppIcons.Spansh);

        public SpanshRouteTypeComboBox CurrentTypeBox
        {
            get
            {
                if (Enum.TryParse<SpanshRouteTypeComboBox>(RouteController.CurrentType.ToString(), out var result))
                {
                    return result;
                }
                return SpanshRouteTypeComboBox.RoadToRiches;
            }
            set
            {
                if (Enum.TryParse<SpanshRouteType>(value.ToString(), out var result))
                {
                    RouteController.SetCurrentRouteTypeCommand.Execute(result);
                }

                OnPropertyChanged(nameof(CurrentTypeBox));
            }
        }

        //The controller is shared, so the type can also be changed from the Spansh view
        private void OnRouteControllerPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SpanshRouteController.CurrentType))
                OnPropertyChanged(nameof(CurrentTypeBox));
        }

        private void OnSpanshStoreLive(object? sender, bool e)
        {
            OnModelLive();
        }

        internal override void OnResetPosition(object? obj)
        {
            ODWindowPosition.ResetWindowPosition(Position, 900, 500);
        }
    }
}