using System.Windows;
using System.Windows.Threading;

namespace ODEliteTracker.Controls.TextBox
{
    public partial class AutoSelectTextBox : System.Windows.Controls.TextBox
    {
        public AutoSelectTextBox()
        {
            GotFocus += AutoSelectTextBox_GotFocus;
        }

        private async void AutoSelectTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (sender is AutoSelectTextBox textBox)
            {
                await Application.Current.Dispatcher.InvokeAsync(textBox.SelectAll, DispatcherPriority.Background);
            }
        }
    }
}
