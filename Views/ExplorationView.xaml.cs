using ODEliteTracker.Extensions;
using ODEliteTracker.Models.Bookmarks;
using ODEliteTracker.ViewModels;
using ODEliteTracker.ViewModels.ModelViews.Bookmarks;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODMVVM.Services.MessageBox;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ODEliteTracker.Views
{
    /// <summary>
    /// Interaction logic for ExplorationView.xaml
    /// </summary>
    public partial class ExplorationView : UserControl
    {
        public ExplorationView()
        {
            InitializeComponent();
            Loaded += ExplorationView_Loaded;
            Unloaded += ExplorationView_Unloaded;
        }

        private void ExplorationView_Loaded(object sender, RoutedEventArgs e)
        {
            if (DataContext is ExplorationViewModel model)
            {
                model.BookmarkManagerViewModel.OnDataChanged.Subscribe(OnBookMarkDataChanged);
            }
        }       

        private void ExplorationView_Unloaded(object sender, RoutedEventArgs e)
        {
            if (DataContext is ExplorationViewModel model)
            {
                model.BookmarkManagerViewModel.OnDataChanged.Unsubscribe(OnBookMarkDataChanged);
            }
        }

        private async void OnBookMarkDataChanged(object? sender, EventArgs e)
        {
            if (sender is not BookmarkManagerViewModel vm)
                return;

            var result = ODDialogService.ShowWithOwner(null, "Unsaved Bookmarks", $"You have unsaved bookmarks changes\nWould you like to save?", MessageBoxButton.YesNo);

            if (result == MessageBoxResult.Yes)
            {
                await vm.SaveBookmarksCommand.ExecuteAsync();
            }
        }

        public Predicate<object> UnsoldExoFilter => obj =>
        {
            if (obj is not StarSystemVM vm)
                return false;

            return vm.HasUnsoldExo;
        };

        public Predicate<object> SoldExoFilter => obj =>
        {
            if (obj is not StarSystemVM vm)
                return false;

            return vm.StarSystem.HasSoldExo;
        };

        public Predicate<object> LostExoFilter => obj =>
        {
            if (obj is not StarSystemVM vm)
                return false;

            return vm.StarSystem.HasLostExo;
        };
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
    }
}
