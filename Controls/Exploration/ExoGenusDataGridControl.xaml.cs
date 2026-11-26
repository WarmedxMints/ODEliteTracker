using EliteJournalReader;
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

        public bool FilterUnscanned
        {
            get { return (bool)GetValue(FilterUnscannedProperty); }
            set { SetValue(FilterUnscannedProperty, value); }
        }

        // Using a DependencyProperty as the backing store for FilterUnscanned.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty FilterUnscannedProperty =
            DependencyProperty.Register(nameof(FilterUnscanned), typeof(bool), typeof(ExoGenusDataGridControl), new PropertyMetadata(false));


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

            if (FilterUnscanned)
            {
                e.Accepted = !vm.Filter && vm.ScanStageEnum == OrganicScanStage.Analyse;
                return;
            }
            e.Accepted = !vm.Filter;
        }

        private void OrganicGrid_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            if (e.Handled)
            {
                return;
            }
            if (sender is not Control control)
            {
                return;
            }
            e.Handled = true;
            var wheelArgs = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            {
                RoutedEvent = MouseWheelEvent,
                Source = control
            };
            var parent = control.Parent as UIElement;
            parent?.RaiseEvent(wheelArgs);
        }
    }
}
