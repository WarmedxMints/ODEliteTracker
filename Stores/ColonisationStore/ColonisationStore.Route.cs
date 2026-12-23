using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using System.Collections.ObjectModel;

namespace ODEliteTracker.Stores
{
    public sealed partial class ColonisationStore
    {
        internal void SaveColonisationRotue(ObservableCollection<ColonisationRouteSystemVM> routeSystems, ColonisationRouteSystemVM? targetSystem)
        {
            List<ColonisationRouteSystem> systems = [];

            systems.AddRange(routeSystems.Select(x => new ColonisationRouteSystem(x)));

            if (targetSystem != null && systems.FirstOrDefault(x => x.SystemAddress == targetSystem.SystemAddress) == null)
            {
                systems.Add(new(targetSystem) { HopNumber = -1 });
            }

            databaseProvider.SaveColonitationRoute(systems, currentCommanderId);

            this.routeSystems = databaseProvider.GetColonisationRoute(currentCommanderId);
        }

        internal void ImportCommandersColonisationRoute(int id)
        {
            routeSystems = databaseProvider.GetColonisationRoute(id);
        }
    }
}
