using ODEliteTracker.ViewModels;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.History
{
    /// <summary>
    /// Interaction logic for JournalHistoryControl.xaml
    /// </summary>
    public partial class JournalHistoryControl : UserControl
    {
        private ScrollViewer? scrollViewer;
        // Where a scroll not yet carried out will end up. VerticalOffset only changes at the next layout
        private double? pendingOffset;

        public JournalHistoryControl()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            scrollViewer = AppLogControl.FindScrollViewer(EntriesGrid);
            // Loaded can be raised more than once
            ((INotifyCollectionChanged)EntriesGrid.Items).CollectionChanged -= OnEntriesChanged;
            ((INotifyCollectionChanged)EntriesGrid.Items).CollectionChanged += OnEntriesChanged;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            ((INotifyCollectionChanged)EntriesGrid.Items).CollectionChanged -= OnEntriesChanged;
        }

        private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            // Live events go in above what the user is reading, so move down with it unless they are at the top
            if (e.Action == NotifyCollectionChangedAction.Add && e.NewStartingIndex == 0 && scrollViewer is { VerticalOffset: > 0 })
            {
                pendingOffset = (pendingOffset ?? scrollViewer.VerticalOffset) + EntriesGrid.RowHeight;
                scrollViewer.ScrollToVerticalOffset(pendingOffset.Value);
            }
        }

        private void EntriesGrid_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            pendingOffset = null;

            // Only when the user scrolls. While searching they use the button, or it could run through the entire history
            if (e.VerticalChange <= 0 || DataContext is not HistoryViewModel { IsSearching: false } viewModel)
                return;

            if (e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - EntriesGrid.RowHeight * 10)
                _ = viewModel.LoadOlderAsync();
        }
    }
}
