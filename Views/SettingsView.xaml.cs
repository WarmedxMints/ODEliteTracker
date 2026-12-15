using ODEliteTracker.Helpers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ODEliteTracker.Views
{
    /// <summary>
    /// Interaction logic for SettingsView.xaml
    /// </summary>
    public partial class SettingsView : UserControl
    {
        public SettingsView()
        {
            InitializeComponent();
        }

        private void CommandersGridMouseWheel(object sender, MouseWheelEventArgs e)
        {
            WpfUiHelpers.BubbleUpMouseWheeel(sender, e);
        }
    }
}