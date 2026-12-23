using ODEliteTracker.Models.Spansh;
using ODEliteTracker.Services;

namespace ODEliteTracker.Stores
{
    public sealed partial class SpanshRouteStore
    {
        private void SetCurrentContainer(SpanshRouteContainer container)
        {
            container.LastUsed = DateTime.UtcNow;
            CurrentTarget = null;
            CurrentContainer = Containers.FirstOrDefault(x => x == container);
            OnCurrentContainerChanged?.Invoke(this, CurrentContainer);
        }

        public SpanshRouteContainer? DeleteContainer(SpanshRouteContainer container)
        {
            containers.Remove(container);
            databaseProvider.DeleteSpanshRoute(container, settingsStore.SelectedCommanderID);
            CurrentContainer = Containers.OrderByDescending(x => x.LastUsed).FirstOrDefault();
            return CurrentContainer;
        }

        public SpanshRouteContainer? GetCurrentContainer(SpanshRouteType routeType)
        {
            if (CurrentContainer != null && CurrentContainer.RouteType == routeType)
                return CurrentContainer;

            var container = Containers.Where(x => x.RouteType == routeType).OrderByDescending(x => x.LastUsed).FirstOrDefault();

            if (container != null)
            {
                CurrentContainer = container;
                CurrentContainer.LastUsed = DateTime.UtcNow;
                return CurrentContainer;
            }

            CurrentContainer = null;
            CurrentIndex = -1;
            return null;
        }

        public void SaveContainers()
        {
            databaseProvider.SaveSpanshRoutes(Containers, settingsStore.SelectedCommanderID);
        }

        public SpanshRouteContainer? ParseCSV(string filename)
        {
            var csv = SpanshCSVParser.ParseCsv(filename);

            if (csv is null)
            {
                return null;
            }

            return ParseCSV(csv);
        }

        public SpanshRouteContainer? ForceParseCSV(string filename, SpanshRouteType csvType)
        {
            var csv = SpanshCSVParser.ForceParse(filename, csvType);

            if (csv is null)
            {
                return null;
            }

            return ParseCSV(csv);
        }

        private SpanshRouteContainer? ParseCSV(CsvParserReturn csv)
        {
            var known = containers.FirstOrDefault(x => x.RouteType == csv.CsvType && x.CreatedDate == csv.FileCreationDate);

            if (known != null)
            {
                known.LastUsed = DateTime.UtcNow;
                SetCurrentContainer(known);
                return known;
            }

            var container = new SpanshRouteContainer(csv, SelectedShipName);

            containers.Add(container);
            SetCurrentContainer(container);
            return container;
        }

        internal void SetSelectedSystem(SpanshTargetSystem target)
        {
            var index = CurrentContainer?.Targets.IndexOf(target);

            if (index != null && index is int i && i >= 0)
            {
                CurrentIndex = i;
            }
        }

        internal void LoadContainer(SpanshRouteContainer routeContainer)
        {
            SetCurrentContainer(routeContainer);
        }
    }
}
