using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Spansh;
using ODEliteTracker.ViewModels;
using ODEliteTracker.ViewModels.ModelViews.Spansh;
using ODEliteTracker.Views.Dialogs;
using ODMVVM.Services.MessageBox;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Views
{
    /// <summary>
    /// Interaction logic for SpanshView.xaml
    /// </summary>
    public partial class SpanshView : UserControl
    {
        public SpanshView()
        {
            InitializeComponent();
        }

        private void ImportCSV(object sender, RoutedEventArgs e)
        {
            if (DataContext is SpanshViewModel vm)
            {
                SpanshCSVImport.BrowseAndImport(Window.GetWindow(this), vm.RouteController);
            }
        }

        private void DataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is DataGrid grid && e.AddedItems.Count > 0)
            {
                grid.ScrollIntoView(e.AddedItems[0]);
            }
        }

        private void ShipGridSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is DataGrid grid && grid.SelectedItem != null)
            {
                grid.ScrollIntoView(grid.SelectedItem);
            }
        }

        private void SpanshRouteListRowMouseClick(object sender, RoutedEventArgs e)
        {
            if (sender is DataGridRow row
                && row.IsLoaded
                && row.DataContext is SpanshRouteTargetViewModel target
                && DataContext is SpanshViewModel vm)
            {
                vm.RouteController.MoveToSystem(target);
            }
        }

        private void ImportDestinationsFromFile(object sender, RoutedEventArgs e)
        {
            if (DataContext is SpanshViewModel vm)
            {
                var filename = ODDialogService.OpenFileDialog(Loc.Get("Browse text files"), "txt", $"{Loc.Get("Text files")}|*.txt", 2);

                if (string.IsNullOrEmpty(filename))
                    return;

                var lines = File.ReadAllLines(filename);

                CheckLineCount(vm, [.. lines]);
            }
        }
        private void ImportDestinationsFromClipboard(object sender, RoutedEventArgs e)
        {
            CloseDestinaionsBtn(sender, e);
            if (DataContext is SpanshViewModel vm)
            {
                var data = Clipboard.GetText(TextDataFormat.Text);

                var lines = new List<string>();
                using StringReader sr = new(data);

                string? line;

                while ((line = sr.ReadLine()) != null)
                {
                    if (string.IsNullOrEmpty(line))
                        continue;

                    lines.Add(line.Trim());
                }

                CheckLineCount(vm, lines);
            }
        }

        private void CheckLineCount(SpanshViewModel vm, List<string> lines)
        {
            if (!vm.ApiController.CurrentApiArgs.CanImportDestinations)
                return;

            if (!vm.ApiController.CurrentApiArgs.CanAddAdditional(lines))
            {
                _ = ODDialogService.ShowWithOwner(Window.GetWindow(this), Loc.Get("Error"), Loc.Get("A maximum of 10 additional systems can be sent to the API"));
                return;
            }

            vm.ApiController.ImportDestinationsCommand.Execute(lines);
            return;
        }

        private void ImportJson(object sender, RoutedEventArgs e)
        {
            CloseDestinaionsBtn(sender, e);
            if (sender is MenuItem item
                && item.Tag is SpanshRouteType routeType
                && DataContext is SpanshViewModel vm)
            {
                var filename = ODDialogService.OpenFileDialog(Loc.Get("Browse json files"), "json", $"{Loc.Get("JSON files")}|*.json", 2);

                if (string.IsNullOrEmpty(filename))
                    return;

                var response = vm.ApiController.ImportJsonRoute(routeType, filename);
                if (!response.Item1)
                {
                    _ = ODDialogService.ShowWithOwner(Window.GetWindow(this), Loc.Get("Error"), $"{response.Item2}");

                }
            }
        }

        private void CloseDestinaionsBtn(object sender, RoutedEventArgs e)
        {
            DestinationsBtn.ClosePopup();
        }

        private async void DatagridLoadingRow(object sender, DataGridRowEventArgs e)
        {
            await Task.Delay(100);
            RefreshShipGridLayout();
        }

        private void RefreshShipGridLayout()
        {
            SavedRoutesDataGrid.Columns[0].Width = 0;
            SavedRoutesDataGrid.UpdateLayout();
            SavedRoutesDataGrid.Columns[0].Width = new DataGridLength(1, DataGridLengthUnitType.Star);
        }
    }
}