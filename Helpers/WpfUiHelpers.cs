using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ODEliteTracker.Helpers
{
    internal static class WpfUiHelpers
    {
        internal static void BubbleUpMouseWheeel(object sender, MouseWheelEventArgs e)
        {
            if (e.Handled) return;

            e.Handled = true;
            var eventArg = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            {
                RoutedEvent = UIElement.MouseWheelEvent,
                Source = sender
            };

            var parent = ((Control)sender).Parent as UIElement;
            parent?.RaiseEvent(eventArg);
        }
    }
}
