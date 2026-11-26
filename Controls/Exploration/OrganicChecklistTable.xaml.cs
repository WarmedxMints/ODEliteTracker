using ODEliteTracker.Extensions;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Interaction logic for OrganicChecklistTable.xaml
    /// </summary>
    public partial class OrganicChecklistTable : UserControl
    {
        public string Title
        {
            get { return (string)GetValue(TitleProperty); }
            set { SetValue(TitleProperty, value); }
        }
        // Using a DependencyProperty as the backing store for Title.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TitleProperty =
            DependencyProperty.Register("Title", typeof(string), typeof(OrganicChecklistTable), new PropertyMetadata(string.Empty));

        public List<OrganicCheckListItemViewModel> Species
        {
            get { return (List<OrganicCheckListItemViewModel>)GetValue(SpeciesProperty); }
            set { SetValue(SpeciesProperty, value); }
        }
        // Using a DependencyProperty as the backing store for Species.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty SpeciesProperty =
            DependencyProperty.Register("Species", typeof(List<OrganicCheckListItemViewModel>), typeof(OrganicChecklistTable), new PropertyMetadata());

        public OrganicCheckListItemViewModel SelectedItem
        {
            get { return (OrganicCheckListItemViewModel)GetValue(SelectedItemProperty); }
            set { SetValue(SelectedItemProperty, value); }
        }
        // Using a DependencyProperty as the backing store for SelectedItem.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty SelectedItemProperty =
            DependencyProperty.Register("SelectedItem", typeof(OrganicCheckListItemViewModel), typeof(OrganicChecklistTable), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));


        public OrganicChecklistTable()
        {
            InitializeComponent();
        }

        private void OrganicScanGrid_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender != null)
            {
                if (sender is DataGrid grid && grid.SelectedItems != null && grid.SelectedItems.Count == 1)
                {
                    DataGridRow? dgr = grid.ItemContainerGenerator.ContainerFromItem(grid.SelectedItem) as DataGridRow;
                    if (dgr is not null && !dgr.IsMouseOver)
                    {
                        dgr.IsSelected = false;
                    }
                }
            }
        }

        private void OrganicScanGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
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
