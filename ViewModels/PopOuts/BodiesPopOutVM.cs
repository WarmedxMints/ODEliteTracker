using ODEliteTracker.Controls;
using System.Windows.Media;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Localisation;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODMVVM.Commands;
using ODMVVM.SharedInstance;
using System.Windows.Data;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.PopOuts
{
    [Flags]
    public enum BodyOverlayFilterOptions
    {
        Biological = 1 << 0,
        GeoLogical = 1 << 1,
        WorthMapping = 1 << 2,
        All = Biological | GeoLogical | WorthMapping
    }

    public record BodyPopOutSettings(BodyOverlayFilterOptions FilterOptions);

    public sealed class BodiesPopOutVM : PopOutViewModel
    {
        private readonly InstanceLease<ExplorationViewContainer> containerLease;
        private readonly SettingsStore settings;

        public BodiesPopOutVM(ISharedInstancePool pool, SettingsStore settings)
        {
            this.settings = settings;
            containerLease = pool.Acquire<ExplorationViewContainer>();
            ViewContainer = containerLease.Instance;
            ViewContainer.Initialise();

            ViewContainer.CurrentSystemChanged.Subscribe(ContainerCurrentSystemChanged);
            settings.ExplorationViewSettings.WorthMappingDetailsChanged.Subscribe(OnWorthMappingDetailsChanged);

            ContainerCurrentSystemChanged(ViewContainer, ViewContainer.CurrentSystem);

            SetBodyFilterCommand = new ODRelayCommand<BodyOverlayFilterOptions>(SetBodyFilter);
        }

        protected override void Dispose()
        {
            ViewContainer.CurrentSystemChanged.Unsubscribe(ContainerCurrentSystemChanged);
            settings.ExplorationViewSettings.WorthMappingDetailsChanged.Unsubscribe(OnWorthMappingDetailsChanged);

            containerLease.Dispose();
        }

        public override string Name => Loc.Get("Bodies Overlay");
        public override bool IsLive => ViewContainer.IsLive;
        public override ImageSource TitleBarIcon { get; } = AppIcons.ToImage(AppIcons.Planet);
        public ICommand SetBodyFilterCommand { get; }
        public ExplorationViewContainer ViewContainer { get; }
        private BodyOverlayFilterOptions filterOptions = BodyOverlayFilterOptions.All;
        public BodyOverlayFilterOptions FilterOptions { get => filterOptions; set { filterOptions = value; OnPropertyChanged(nameof(FilterOptions)); } }
        private CollectionViewSource? bodiesViewSource;
        public CollectionViewSource? BodiesViewSource
        {
            get => bodiesViewSource;
            set
            {
                bodiesViewSource = value;
                OnPropertyChanged(nameof(BodiesViewSource));
            }
        }

        private void ContainerCurrentSystemChanged(object? sender, StarSystemVM? e)
        {
            if (e == null)
            {
                BodiesViewSource = null;
                return;
            }

            var cvs = new CollectionViewSource()
            {
                Source = e.Bodies
            };

            cvs.LiveFilteringProperties.Add(nameof(SystemBodyVM.BiologicalSignals));
            cvs.LiveFilteringProperties.Add(nameof(SystemBodyVM.GeoSignals));
            cvs.LiveFilteringProperties.Add(nameof(SystemBodyVM.Value));
            cvs.LiveSortingProperties.Add(nameof(SystemBodyVM.BodyID));
            cvs.Filter += BodiesFilter;
            cvs.IsLiveFilteringRequested = true;
            cvs.IsLiveSortingRequested = true;
            BodiesViewSource = cvs;
        }

        private void BodiesFilter(object sender, FilterEventArgs e)
        {
            if (e.Item is not SystemBodyVM vm)
            {
                e.Accepted = false;
                return;
            }

            if (!vm.IsPlanet)
            {
                e.Accepted = false;
                return;
            }
            var ret = new bool[3];

            var viewSettings = settings.ExplorationViewSettings;

            ret[0] = vm.BiologicalSignals > 0 && FilterOptions.HasFlag(BodyOverlayFilterOptions.Biological);
            ret[1] = vm.GeoSignals > 0 && FilterOptions.HasFlag(BodyOverlayFilterOptions.GeoLogical);
            ret[2] = vm.Value >= viewSettings.WorthMappingValue && FilterOptions.HasFlag(BodyOverlayFilterOptions.WorthMapping)
                && viewSettings.WorthMappingDistance == 0 || vm.DistanceFromArrival <= viewSettings.WorthMappingDistance;

            e.Accepted = ret.Any(x => x);
        }

        private void SetBodyFilter(BodyOverlayFilterOptions options)
        {
            if ((FilterOptions & options) == options)
            {
                FilterOptions &= ~options;
                BodiesViewSource?.View?.Refresh();
                return;
            }
            FilterOptions |= options;
            BodiesViewSource?.View?.Refresh();
        }

        private void OnWorthMappingDetailsChanged(object? sender, EventArgs e)
        {
            BodiesViewSource?.View?.Refresh();
        }

        internal override JObject? GetAdditionalSettings()
        {
            return JObject.FromObject(new BodyPopOutSettings(FilterOptions));
        }

        protected override void ParamsUpdated()
        {
            var settings = AdditionalSettings?.ToObject<BodyPopOutSettings>();
            if (settings != null)
                FilterOptions = settings.FilterOptions;
        }
    }
}