using ODEliteTracker.Extensions;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Interaction logic for ExplorationRouteControl.xaml
    /// </summary>
    public partial class ExplorationRouteControl : UserControl
    {
        public ExplorationRouteControl()
        {
            InitializeComponent();
        }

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

        private void DataGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.Handled)
            {
                return;
            }
            var wheelArgs = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            {
                RoutedEvent = MouseWheelEvent,
            };
            if (sender is DependencyObject dependency)
            {
                wheelArgs.Source = dependency;
                var p = dependency.FindParentByType<ScrollViewer>();
                p?.RaiseEvent(wheelArgs);
                e.Handled = true;
                return;
            }
            if (sender is not Control control)
            {
                return;
            }
            var parent = control.Parent as UIElement;
            parent?.RaiseEvent(wheelArgs);
            e.Handled = true;
        }

        private void BodiesDataGrid_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is DataGrid dataGrid)
            {
                dataGrid.ItemContainerGenerator.StatusChanged += (container, e) => ItemContainerGenerator_StatusChanged(container, dataGrid);
                dataGrid.Items.SortDescriptions.Clear();
                dataGrid.Items.SortDescriptions.Add(new System.ComponentModel.SortDescription("BodyID", System.ComponentModel.ListSortDirection.Ascending));
                dataGrid.Items.Filter = BodiesFilter;
            }
        }

        private bool BodiesFilter(object obj)
        {
            if (obj is not SystemBodyVM vm
                || vm.IsNonBody
                || vm.ScanState == ScanState.Dss
                || !vm.Valuable)
                return false;
            return true;
        }
    }
}
