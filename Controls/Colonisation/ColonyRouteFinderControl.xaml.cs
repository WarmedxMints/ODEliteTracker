using ODEliteTracker.ViewModels;
using ODMVVM.Services.MessageBox;
using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.Colonisation
{
    /// <summary>Finds a route for a chain of colonies from the systems the user has plotted through.</summary>
    public partial class ColonyRouteFinderControl : UserControl
    {
        public ColonyRouteFinderControl()
        {
            InitializeComponent();
        }

        private void OnClear(object sender, RoutedEventArgs e) => Clear(false, "Empty the bucket? The start and the target stay.");

        private void OnNextBridge(object sender, RoutedEventArgs e) => Clear(true, "Empty the bucket and start again from this target?");

        private void Clear(bool next, string question)
        {
            if (DataContext is not ColonisationRoutePlannerViewModel vm)
                return;

            if (ODDialogService.ShowWithOwner(Window.GetWindow(this), "Route Finder", question, MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                vm.RouteFinder.Clear(next);
        }

        private void OnUseRoute(object sender, RoutedEventArgs e)
        {
            if (DataContext is not ColonisationRoutePlannerViewModel vm || vm.RouteFinder.SelectedRoute is not { } route)
                return;

            var add = false;
            if (vm.RouteSystems.Count > 0)
            {
                var result = ODDialogService.ShowWithOwner(Window.GetWindow(this), "Route Options", "Add to Route or Replace Current?", MessageBoxButton.YesNoCancel, "_Add", "_Replace");
                if (result is not (MessageBoxResult.Yes or MessageBoxResult.No))
                    return;
                add = result == MessageBoxResult.Yes;
            }
            vm.UseFoundRoute(route, add);
        }
    }
}
