using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace ODEliteTracker.Controls
{
    /// <summary>
    /// Interaction logic for AppLogControl.xaml
    /// </summary>
    public partial class AppLogControl : UserControl
    {
        private ScrollViewer? _scrollViewer;

        public AppLogControl()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _scrollViewer = FindScrollViewer(LogListView);

            if (LogListView.Items is INotifyCollectionChanged notifyCollection)
            {
                notifyCollection.CollectionChanged += OnLogCollectionChanged;
            }

            _scrollViewer?.ScrollToEnd();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (LogListView.Items is INotifyCollectionChanged notifyCollection)
            {
                notifyCollection.CollectionChanged -= OnLogCollectionChanged;
            }
        }

        private void OnLogCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action != NotifyCollectionChangedAction.Add || _scrollViewer is null)
                return;

            // Only auto-scroll if the user is already at (or within 20px of) the bottom
            bool isAtBottom = _scrollViewer.VerticalOffset >= _scrollViewer.ScrollableHeight - 20;
            if (isAtBottom)
            {
                _scrollViewer.ScrollToEnd();
            }
        }

        private static ScrollViewer? FindScrollViewer(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is ScrollViewer viewer)
                    return viewer;

                var result = FindScrollViewer(child);
                if (result != null)
                    return result;
            }
            return null;
        }
    }
}
