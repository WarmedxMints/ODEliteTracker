using ODEliteTracker.Extensions;
using ODEliteTracker.Models;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Interaction logic for TreeViewBodies.xaml
    /// </summary>
    public partial class TreeViewBodies : UserControl
    {
        public TreeViewBodies()
        {
            InitializeComponent();
            Loaded += TreeViewBodies_Loaded;
        }

        private void TreeViewBodies_Loaded(object sender, RoutedEventArgs e)
        {
            var dpd = DependencyPropertyDescriptor.FromProperty(ItemsControl.ItemsSourceProperty, typeof(DataGrid));
            dpd?.AddValueChanged(BodiesGrid, SetupDataGridCollectionView);
            SetupDataGridCollectionView(null, EventArgs.Empty);
        }

        private void SetupDataGridCollectionView(object? sender, EventArgs e)
        {
            BodiesGrid.SortDataGrid([new SortDescription(nameof(SystemBodyVM.BodyID), ListSortDirection.Ascending)]);
        }

        public List<TreeViewBodyVM> TreeViewVMS
        {
            get { return (List<TreeViewBodyVM>)GetValue(TreeViewVMSProperty); }
            set { SetValue(TreeViewVMSProperty, value); }
        }

        // Using a DependencyProperty as the backing store for MyProperty.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TreeViewVMSProperty =
            DependencyProperty.Register(nameof(TreeViewVMS), typeof(List<TreeViewBodyVM>), typeof(TreeViewBodies), new PropertyMetadata());


        public BodyInfoDisplay BodyInfoDisplay
        {
            get { return (BodyInfoDisplay)GetValue(BodyInfoDisplayProperty); }
            set { SetValue(BodyInfoDisplayProperty, value); }
        }

        // Using a DependencyProperty as the backing store for BodyInfoDisplay.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty BodyInfoDisplayProperty =
            DependencyProperty.Register(nameof(BodyInfoDisplay), typeof(BodyInfoDisplay), typeof(TreeViewBodies), new PropertyMetadata());

        public ExplorationViewContainer ViewContainer
        {
            get { return (ExplorationViewContainer)GetValue(ViewContainerProperty); }
            set { SetValue(ViewContainerProperty, value); }
        }

        // Using a DependencyProperty as the backing store for ViewContainer.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty ViewContainerProperty =
            DependencyProperty.Register(nameof(ViewContainer), typeof(ExplorationViewContainer), typeof(TreeViewBodies), new PropertyMetadata());

        private void BodiesGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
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

        private void DataGridRow_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is DataGridRow row && row.DataContext is TreeViewBodyVM vm)
            {
                Point mousePos = Mouse.GetPosition(row);
                Rect bounds = new(0, 0, row.ActualWidth, 22);

                bool isInside = bounds.Contains(mousePos);

                if (!isInside)
                {
                    return;
                }
                ViewContainer.SetSelectedBody(vm);
                e.Handled = true;
            }
        }
    }
}
