using ODEliteTracker.Models.Spansh;
using ODEliteTracker.ViewModels.ModelViews.Spansh;
using ODMVVM.Services.MessageBox;
using System.IO;
using System.Windows;

namespace ODEliteTracker.Views.Dialogs
{
    /// <summary>
    /// CSV import for the Spansh view and overlay. They share a route controller, so any
    /// messages are shown here, by the window the import was started from.
    /// </summary>
    internal static class SpanshCSVImport
    {
        internal static void BrowseAndImport(Window? owner, SpanshRouteController controller)
        {
            var filename = ODDialogService.OpenFileDialog("Browse csv files", "csv", "csv files (*.csv)|*.csv", 2);

            if (!string.IsNullOrEmpty(filename))
                Import(owner, controller, filename);
        }

        internal static void Import(Window? owner, SpanshRouteController controller, string filename)
        {
            if (controller.ParseCSV(filename))
                return;

            var selector = new SpanshCSVSelector()
            {
                Owner = owner
            };
            selector.ShowDialog();

            if (selector.Result <= SpanshRouteType.None || controller.ForceParseCSV(filename, selector.Result))
                return;

            ODDialogService.ShowWithOwner(owner, "Unable to parse CSV", $"Error parsing {Path.GetFileName(filename)}", MessageBoxButton.OK);
        }
    }
}
