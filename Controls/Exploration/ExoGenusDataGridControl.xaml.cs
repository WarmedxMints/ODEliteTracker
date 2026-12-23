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