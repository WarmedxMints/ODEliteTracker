using ODEliteTracker.Helpers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Interaction logic for OrganicVariantControl.xaml
    /// </summary>
    public partial class OrganicVariantControl : UserControl
    {
        public OrganicVariantControl()
        {
            InitializeComponent();
        }

        private void ListBox_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            WpfUiHelpers.BubbleUpMouseWheeel(sender, e);
        }
    }
}