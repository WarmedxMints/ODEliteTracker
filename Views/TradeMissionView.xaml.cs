using ODEliteTracker.Helpers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ODEliteTracker.Views
{
    /// <summary>
    /// Interaction logic for TradeMissionView.xaml
    /// </summary>
    public partial class TradeMissionView : UserControl
    {
        public TradeMissionView()
        {
            InitializeComponent();
        }

        private void DataGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            WpfUiHelpers.BubbleUpMouseWheeel(sender, e);
        }
    }
}