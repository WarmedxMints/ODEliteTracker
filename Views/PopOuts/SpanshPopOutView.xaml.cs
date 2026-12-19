using ODEliteTracker.ViewModels.PopOuts;
using ODEliteTracker.Views.Dialogs;
using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Views.PopOuts
{
    /// <summary>
    /// Interaction logic for SpanshPopOutView.xaml
    /// </summary>
    public partial class SpanshPopOutView : UserControl
    {
        public SpanshPopOutView()
        {
            InitializeComponent();
        }

        private void ImportCSV(object sender, RoutedEventArgs e)
        {
            if (DataContext is SpanshPopOutViewModel vm)
            {
                SpanshCSVImport.BrowseAndImport(Window.GetWindow(this), vm.RouteController);
            }
        }
    }
}