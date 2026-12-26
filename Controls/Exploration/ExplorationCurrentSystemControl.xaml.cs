using ODEliteTracker.Extensions;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.ViewModels.Interfaces;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Interaction logic for ExplorationCurrentSystemControl.xaml
    /// </summary>
    public partial class ExplorationCurrentSystemControl : UserControl
    {
        private ExplorationViewSettings? viewSettings;
        private BodyFilterOptions? appliedFilters;
        private (ulong Value, ulong Distance)? appliedWorthMapping;
        public ExplorationCurrentSystemControl()
        {
            InitializeComponent();
            BodiesGrid.ItemsFilter = BodiesFilter;
            //This comes before the rows are made. Sorting or filtering once loaded would make them all twice
            DataContextChanged += (_, _) => ApplyViewSettings();
            Loaded += ExplorationCurrentSystemControl_Loaded;
            Unloaded += ExplorationCurrentSystemControl_Unloaded;
        }

        private void ExplorationCurrentSystemControl_Unloaded(object sender, RoutedEventArgs e)
        {
            if (DataContext is IExplorationView vm)
            {
                vm.ChangeSelectedBody -= OnChangeSelectedBody;
                vm.ViewSettings.WorthMappingDetailsChanged.Unsubscribe(OnWorthMappingDetailsChanged);

                if (vm is ExplorationViewContainer container)
                    container.PropertyChanged -= Container_PropertyChanged;
            }
        }

        private void ExplorationCurrentSystemControl_Loaded(object sender, RoutedEventArgs e)
        {
            if (DataContext is IExplorationView vm)
            {
                vm.ChangeSelectedBody += OnChangeSelectedBody;
                vm.ViewSettings.WorthMappingDetailsChanged.Subscribe(OnWorthMappingDetailsChanged);
                //The sorting and filter options may have been changed on another tab
                ApplyViewSettings();
                if (vm is ExplorationViewContainer container)
                    container.PropertyChanged += Container_PropertyChanged;
            }
        }

        private void ApplyViewSettings()
        {
            if (DataContext is not IExplorationView vm)
                return;

            viewSettings = vm.ViewSettings;
            SortCurrentSystemBodiesGrid();

            //The rows can be sorted by whether they are worth mapping
            var worthMapping = (viewSettings.WorthMappingValue, viewSettings.WorthMappingDistance);
            if (appliedFilters == viewSettings.BodyFilters && appliedWorthMapping == worthMapping)
                return;
            appliedFilters = viewSettings.BodyFilters;
            appliedWorthMapping = worthMapping;
            BodiesGrid.RefreshGrid();
        }

        private void OnWorthMappingDetailsChanged(object? sender, EventArgs e) => ApplyViewSettings();

        private void Container_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (sender is ExplorationViewContainer vm && e.PropertyName == nameof(ExplorationViewContainer.SelectedBody))
            {
                if (vm.SelectedBody != null && BodiesGrid.Contains(vm.SelectedBody))
                    BodiesGrid.ScrollIntoView(vm.SelectedBody);
            }
        }

        private void SortCurrentSystemBodiesGrid()
        {
            if (viewSettings is null)
            {
                return;
            }

            List<SortDescription> sortDescriptions = [];

            if (viewSettings.ExcludeStarsFromSorting)
            {
                sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.IsStar), ListSortDirection.Ascending));
            }

            if (viewSettings.ExcludeNonBodies)
            {
                sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.IsNonBody), ListSortDirection.Ascending));
            }

            //Always put api bodies below scanned ones
            sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.IsApiBody), ListSortDirection.Ascending));

            switch (viewSettings.BodySortingOptions)
            {
                case BodySortCategory.Gravity:
                    sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.SurfaceGravity), viewSettings.SortDirection));
                    break;
                case BodySortCategory.Distance:
                    sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.DistanceFromArrival), viewSettings.SortDirection));
                    break;
                case BodySortCategory.Type:
                    sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.PlanetClass), viewSettings.SortDirection));
                    break;
                case BodySortCategory.Name:
                    sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.BodyNameSorting), viewSettings.SortDirection));
                    break;
                case BodySortCategory.BodyId:
                    sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.BodyID), viewSettings.SortDirection));
                    break;
                case BodySortCategory.BioSignals:
                    sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.BiologicalSignals), viewSettings.SortDirection));
                    break;
                case BodySortCategory.GeoSignals:
                    sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.GeoSignals), viewSettings.SortDirection));
                    break;
                case BodySortCategory.MiningSignals:
                    sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.PlanetaryMiningSignals), viewSettings.SortDirection));
                    break;
                case BodySortCategory.WorthMappingValue:
                    sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.WorthMapping), viewSettings.SortDirection));
                    sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.Value), viewSettings.SortDirection));
                    break;
                case BodySortCategory.WorthMappingDistance:
                    sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.WorthMapping), viewSettings.SortDirection));
                    sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.DistanceFromArrival), viewSettings.SortDirection.Reverse()));
                    break;
                case BodySortCategory.WorthMappingBodyID:
                    sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.WorthMapping), viewSettings.SortDirection));
                    sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.BodyID), viewSettings.SortDirection.Reverse()));
                    break;
                case BodySortCategory.Value:
                    sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.Value), viewSettings.SortDirection));
                    break;
                case BodySortCategory.None:
                    break;
                default:
                    sortDescriptions.Add(new SortDescription(nameof(SystemBodyVM.Value), viewSettings.SortDirection));
                    break;
            }

            BodiesGrid.ItemsSortDescriptions = sortDescriptions;
        }

        private Predicate<object> BodiesFilter => obj =>
        {
            if (obj is not SystemBodyVM vm || viewSettings == null)
                return false;

            if (viewSettings.BodyFilters.HasFlag(BodyFilterOptions.NonBodies) && vm.IsNonBody)
                return false;
            if (viewSettings.BodyFilters.HasFlag(BodyFilterOptions.ApiBodies) && vm.ScanState < Models.Galaxy.ScanState.Fss)
                return false;
            if (viewSettings.BodyFilters.HasFlag(BodyFilterOptions.Stars) && vm.IsStar)
                return false;
            if (viewSettings.BodyFilters.HasFlag(BodyFilterOptions.MetalRichBody) && vm.PlanetClass == EliteJournalReader.PlanetClass.MetalRichBody)
                return false;
            if (viewSettings.BodyFilters.HasFlag(BodyFilterOptions.HighMetalContentBody) && vm.PlanetClass == EliteJournalReader.PlanetClass.HighMetalContentBody)
                return false;
            if (viewSettings.BodyFilters.HasFlag(BodyFilterOptions.RockyBody) && vm.PlanetClass == EliteJournalReader.PlanetClass.RockyBody)
                return false;
            if (viewSettings.BodyFilters.HasFlag(BodyFilterOptions.IcyBody) && vm.PlanetClass == EliteJournalReader.PlanetClass.IcyBody)
                return false;
            if (viewSettings.BodyFilters.HasFlag(BodyFilterOptions.RockyIceBody) && vm.PlanetClass == EliteJournalReader.PlanetClass.RockyIceBody)
                return false;
            if (viewSettings.BodyFilters.HasFlag(BodyFilterOptions.EarthlikeBody) && vm.PlanetClass == EliteJournalReader.PlanetClass.EarthlikeBody)
                return false;
            if (viewSettings.BodyFilters.HasFlag(BodyFilterOptions.WaterWorld) && vm.PlanetClass == EliteJournalReader.PlanetClass.WaterWorld)
                return false;
            if (viewSettings.BodyFilters.HasFlag(BodyFilterOptions.WaterWorld) && vm.PlanetClass == EliteJournalReader.PlanetClass.WaterWorld)
                return false;
            if (viewSettings.BodyFilters.HasFlag(BodyFilterOptions.GasGiants) && vm.PlanetClass > EliteJournalReader.PlanetClass.WaterWorld)
                return false;
            return true;
        };

        private void OnChangeSelectedBody(object? sender, SystemBodyVM e)
        {
            Application.Current.Dispatcher.InvokeAsync(() =>
            {
                if (sender is IExplorationView vm && BodiesGrid.Contains(e))
                {
                    BodiesGrid.ScrollIntoView(e);
                    vm.SetSelectedBody(e);
                }
            });
        }

        public StarSystemVM SystemVM
        {
            get { return (StarSystemVM)GetValue(SystemVMProperty); }
            set { SetValue(SystemVMProperty, value); }
        }

        // Using a DependencyProperty as the backing store for SystemVM.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty SystemVMProperty =
            DependencyProperty.Register(nameof(SystemVM), typeof(StarSystemVM), typeof(ExplorationCurrentSystemControl), new PropertyMetadata(null));

        private void DataGrid_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is DataGrid dataGrid)
            {
                dataGrid.ItemContainerGenerator.StatusChanged += (container, e) => ItemContainerGenerator_StatusChanged(container, dataGrid);
            }
        }

        private void DataGrid_Unloaded(object sender, RoutedEventArgs e)
        {
            if (sender is DataGrid dataGrid)
                dataGrid.ItemContainerGenerator.StatusChanged -= (container, e) => ItemContainerGenerator_StatusChanged(container, dataGrid);
        }

        private static void ItemContainerGenerator_StatusChanged(object? container, DataGrid dataGrid)
        {
            if (container is ItemContainerGenerator icg && icg.Status == System.Windows.Controls.Primitives.GeneratorStatus.ContainersGenerated)
            {
                foreach (DataGridColumn col in dataGrid.Columns)
                {
                    DataGridLength width = col.Width;
                    col.Width = 0;
                    col.Width = width;
                }
            }
        }
    }
}