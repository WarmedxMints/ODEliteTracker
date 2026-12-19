using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.History
{
    /// <summary>
    /// Interaction logic for NotificationHistoryControl.xaml
    /// </summary>
    public partial class NotificationHistoryControl : UserControl
    {
        private ScrollViewer? scrollViewer;

        public NotificationHistoryControl()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            scrollViewer = AppLogControl.FindScrollViewer(NotificationListView);
            ((INotifyCollectionChanged)NotificationListView.Items).CollectionChanged -= OnEntriesChanged;
            ((INotifyCollectionChanged)NotificationListView.Items).CollectionChanged += OnEntriesChanged;
            scrollViewer?.ScrollToEnd();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            ((INotifyCollectionChanged)NotificationListView.Items).CollectionChanged -= OnEntriesChanged;
        }

        private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            // Only auto-scroll if the user is already at (or within 20px of) the bottom
            if (e.Action == NotifyCollectionChangedAction.Add
                && scrollViewer != null
                && scrollViewer.VerticalOffset >= scrollViewer.ScrollableHeight - 20)
            {
                scrollViewer.ScrollToEnd();
            }
        }
    }
}
