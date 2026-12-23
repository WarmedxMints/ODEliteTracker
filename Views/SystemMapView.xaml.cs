using System.Windows;
using System.Windows.Controls;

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
    }
}
