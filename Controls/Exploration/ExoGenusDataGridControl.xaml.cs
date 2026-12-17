using EliteJournalReader;
using ODEliteTracker.Helpers;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Interaction logic for ExoGenusDataGridControl.xaml
    /// </summary>
    public partial class ExoGenusDataGridControl : UserControl
    {
        public ExoGenusDataGridControl()
        {
            InitializeComponent();
            OrganicGrid.Loaded += OrganicGrid_Loaded;
        }

        public Predicate<object> OrganicFilter
        {
            get { return (Predicate<object>)GetValue(OrganicFilterProperty); }
            set { SetValue(OrganicFilterProperty, value); }
        }

        // Using a DependencyProperty as the backing store for OrganicFilter.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty OrganicFilterProperty =
            DependencyProperty.Register(nameof(OrganicFilter), typeof(Predicate<object>), typeof(ExoGenusDataGridControl), new PropertyMetadata(null, OnOrganicFilterChanged));

        private static void OnOrganicFilterChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ExoGenusDataGridControl control && control.TryFindResource("SortedGenar") is CollectionViewSource source)
                source.View?.Refresh();
        }

        private void OrganicGrid_Loaded(object sender, RoutedEventArgs e)
        {
            Application.Current.Dispatcher.InvokeAsync(() =>
            {
                if (TryFindResource("SortedGenar") is CollectionViewSource source)
                {
                    source.SortDescriptions.Clear();
                    source.SortDescriptions.Add(new System.ComponentModel.SortDescription(nameof(OrganicScanItemViewModel.GenusEnglish), System.ComponentModel.ListSortDirection.Ascending));
                    source.LiveFilteringProperties.Clear();
                    source.LiveFilteringProperties.Add(nameof(OrganicScanItemViewModel.Filter));
                    source.LiveFilteringProperties.Add(nameof(OrganicScanItemViewModel.ScanStageEnum));
                    source.IsLiveFilteringRequested = true;
                    source?.View?.Refresh();
                }
            }, System.Windows.Threading.DispatcherPriority.Render);
        }

        private void BioFilter(object sender, FilterEventArgs e)
        {
            if (e.Item is not OrganicScanItemViewModel vm)
            {
                e.Accepted = false;
                return;
            }

            if (OrganicFilter != null)
            {
                e.Accepted = OrganicFilter.Invoke(vm);
                return;
            }
            e.Accepted = !vm.Filter;
        }

        private void OrganicGrid_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            WpfUiHelpers.BubbleUpMouseWheeel(sender, e);
        }
    }
}