using ODEliteTracker.ViewModels;
using ODEliteTracker.ViewModels.ModelViews.SystemMap;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace ODEliteTracker.Views
{
    /// <summary>
    /// Interaction logic for SystemMapView.xaml
    /// </summary>
    public partial class SystemMapView : UserControl
    {
        public SystemMapView()
        {
            InitializeComponent();
        }

        private void FitToView_Click(object sender, RoutedEventArgs e)
        {
            if (Orrery.IsVisible)
                Orrery.FitToView();
            else
                Map.FitToView();
        }

        private void Worthwhile_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            // The scroll bar is part of the list too
            if (e.ChangedButton != MouseButton.Left || GetContext(e.OriginalSource) is not MapWorthwhileBody body)
                return;

            if (Orrery.IsVisible)
                Orrery.Follow(body.Id);
            else
                Map.GoTo(body.Id);
        }

        private void ShowCollision_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not SystemMapViewModel viewModel || GetContext(sender) is not MapCollisionVM collision)
                return;

            viewModel.ShowCollision(collision);
            // It has no size until it has been shown
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Orrery.Follow(collision.Collision.First.Id));
        }

        /// <summary>Part of a line of text isn't a FrameworkElement.</summary>
        private static object? GetContext(object source) => (source as FrameworkElement)?.DataContext ?? (source as FrameworkContentElement)?.DataContext;
    }
}
