using ODEliteTracker.Extensions;
using ODEliteTracker.ViewModels.Interfaces;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Interaction logic for ExplorationTreeViewSystem.xaml
    /// </summary>
    public partial class ExplorationTreeViewSystem : UserControl
    {
        public ExplorationTreeViewSystem()
        {
            InitializeComponent();
            Loaded += ExplorationTreeViewSystem_Loaded;
            Unloaded += ExplorationTreeViewSystem_Unloaded;
        }

        private void ExplorationTreeViewSystem_Loaded(object sender, RoutedEventArgs e)
        {
            if (DataContext is IExplorationView vm)
            {
                vm.ChangeSelectedBody += OnChangeSelectedBody;
                vm.ChangedTvSelectedBody += Vm_ChangedTvSelectedBody;
            }
        }

        private void ExplorationTreeViewSystem_Unloaded(object sender, RoutedEventArgs e)
        {
            if (DataContext is IExplorationView vm)
            {
                vm.ChangeSelectedBody -= OnChangeSelectedBody;
                vm.ChangedTvSelectedBody -= Vm_ChangedTvSelectedBody;
                var dpd = DependencyPropertyDescriptor.FromProperty(ItemsControl.ItemsSourceProperty, typeof(DataGrid));
                dpd?.AddValueChanged(BodiesGrid, SetupDataGridCollectionView);
                SetupDataGridCollectionView(null, EventArgs.Empty);
            }
        }

        private void SetupDataGridCollectionView(object? sender, EventArgs e)
        {
            BodiesGrid.SortDataGrid([new SortDescription(nameof(SystemBodyVM.BodyID), ListSortDirection.Ascending)]);
        }

        private async void Vm_ChangedTvSelectedBody(object? sender, TreeViewBodyVM e)
        {
            var path = e.GetPath();

            var currentGrid = BodiesGrid;
            DataGridRow? targetRow = null;

            for (var i = 0; i < path.Count; i++)
            {
                TreeViewBodyVM currentItem = path[i];
                bool isLastItem = (i == path.Count - 1);

                currentGrid.ScrollIntoView(currentItem);

                await currentGrid.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);

                targetRow = (DataGridRow)currentGrid.ItemContainerGenerator.ContainerFromItem(currentItem);
                if (targetRow == null)
                    break;

                if (!isLastItem)
                {
                    targetRow.UpdateLayout();

                    // 3. Wait for the RowDetailsTemplate and reusable UserControl to load
                    await targetRow.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);

                    // 4. Find the reusable UserControl inside this row, then get its DataGrid
                    var childControl = DependencyObjectExtenstions.FindVisualChild<TreeViewBodies>(targetRow);
                    if (childControl == null)
                        break;

                    currentGrid = childControl.BodiesGrid;
                    if (currentGrid == null)
                        break;
                }
            }     
        }

        private void OnChangeSelectedBody(object? sender, SystemBodyVM e)
        {
            if (e.IsNonBody)
                return;
            if (sender is IExplorationView vm)
            {
                vm.SetSelectedBody(e);
            }
        }

        private void DataGridRow_PreviewMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is DataGridRow row && row.DataContext is TreeViewBodyVM vm && DataContext is ExplorationViewContainer viewModel)
            {
                Point mousePos = Mouse.GetPosition(row);
                Rect bounds = new(0, 0, row.ActualWidth, 22);

                bool isInside = bounds.Contains(mousePos);

                if (!isInside)
                {
                    return;
                }
                viewModel.SetSelectedBody(vm);
                e.Handled = true;
            }
        }


    }
}
