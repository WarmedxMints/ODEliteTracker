using System.Collections.Specialized;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Interaction logic for ExplorationStatisticsControl.xaml
    /// </summary>
    public partial class ExplorationStatisticsControl : UserControl
    {
        public ExplorationStatisticsControl()
        {
            InitializeComponent();
            ((INotifyCollectionChanged)LocationsGrid.Items.SortDescriptions).CollectionChanged += OnSortingChanged;
        }

        private void OnSortingChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            // Otherwise the headers still act as sorted, and the first click sorts the wrong way
            if (LocationsGrid.Items.SortDescriptions.Count > 0)
                return;

            foreach (var column in LocationsGrid.Columns)
                column.SortDirection = null;
        }
    }
}
