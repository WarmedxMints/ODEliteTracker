using ODEliteTracker.ViewModels.ModelViews.SystemMap;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace ODEliteTracker.Controls.SystemMap
{
    /// <summary>
    /// Interaction logic for GameDatePicker.xaml
    /// </summary>
    public partial class GameDatePicker : UserControl
    {
        public GameDatePicker()
        {
            InitializeComponent();
        }

        private void UserControl_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            // The boxes don't exist until it has been laid out
            if (IsVisible)
                Dispatcher.BeginInvoke(DispatcherPriority.Input, () => MoveFocus(new TraversalRequest(FocusNavigationDirection.First)));
        }

        private void TextBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => (sender as System.Windows.Controls.TextBox)?.SelectAll();

        private void DatePart_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            Step(sender, e.Delta > 0);
            e.Handled = true;
        }

        private void DatePart_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key is not Key.Up and not Key.Down)
                return;

            Step(sender, e.Key == Key.Up);
            e.Handled = true;
        }

        private static void Step(object sender, bool more)
        {
            if ((sender as FrameworkElement)?.DataContext is DatePartVM part)
                (more ? part.MoreCommand : part.LessCommand).Execute(null);
        }
    }
}
