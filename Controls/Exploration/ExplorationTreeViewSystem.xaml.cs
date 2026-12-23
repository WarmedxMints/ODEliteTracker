using ODEliteTracker.ViewModels.Interfaces;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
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
            }
        }

        private void Vm_ChangedTvSelectedBody(object? sender, TreeViewBodyVM e)
        {
            //A body that was just found needs its row laid out first
            Dispatcher.InvokeAsync(() => BodiesGrid.ScrollIntoView(e), DispatcherPriority.Loaded);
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
            if (sender is DataGridRow { DataContext: TreeViewBodyVM vm } && DataContext is ExplorationViewContainer viewModel)
            {
                if (!vm.IsBarycentre)
                    viewModel.SetSelectedBody(vm);
                e.Handled = true;
            }
        }
    }
}