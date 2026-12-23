using ODEliteTracker.Controls.SystemMap;
using ODEliteTracker.ViewModels;
using ODMVVM.SystemMap;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace ODEliteTracker.Views
{
    /// <summary>
    /// Interaction logic for ColonyPlannerView.xaml
    /// </summary>
    public partial class ColonyPlannerView : UserControl
    {
        public ColonyPlannerView()
        {
            InitializeComponent();
            Slots.Map = Map;
        }

        private void FitToView_Click(object sender, RoutedEventArgs e) => Map.FitToView();

        private void Map_BodyClicked(object? sender, EventArgs e)
        {
            // Nothing changes when it is the body of the build being looked at
            if (DataContext is ColonyPlannerViewModel planner)
                planner.ShowBody();
        }

        private void Map_SlotRightClicked(object? sender, MapSlotEventArgs e)
        {
            if (DataContext is not ColonyPlannerViewModel { IsClosed: false } planner)
                return;

            Slots.Hide();
            var menu = SlotMenu.Create(planner, e);
            menu.PlacementTarget = Map;
            menu.Placement = PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        private void Share_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not ColonyPlannerViewModel planner)
                return;

            var menu = SlotMenu.CreateShare(planner);
            menu.PlacementTarget = (Button)sender;
            menu.Placement = PlacementMode.Top;
            menu.IsOpen = true;
        }

        private void Slots_SlotsChosen(object? sender, SlotsChosenEventArgs e)
        {
            if (DataContext is ColonyPlannerViewModel planner)
                planner.SetSlots(e.BodyId, e.IsSurface, e.Number);
        }

        private void Builds_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (Builds.SelectedItem is { } build)
                Builds.ScrollIntoView(build);
        }
    }
}
