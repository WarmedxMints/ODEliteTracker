using ODEliteTracker.Models.Spansh;
using ODEliteTracker.ViewModels.ModelViews.Spansh;

namespace ODEliteTracker.Stores
{
    public sealed partial class SpanshRouteStore
    {
        public async Task<List<ApiRouteSystemVM>> CheckSystemNamesWithSpansh(List<ApiRouteSystemVM> systems)
        {
            //Store a list of all the names we get in each in case one matches something later in the list
            HashSet<string> spanshResults = [];

            List<ApiRouteSystemVM> systemsNotFound = [];
            foreach (var system in systems)
            {
                if (system.Status == NameCheckStatus.Good)
                    continue;
                if (spanshResults.Contains(system.SystemName, StringComparer.InvariantCultureIgnoreCase))
                {
                    system.Status = NameCheckStatus.Good;
                    continue;
                }

                var results = await spanshClient.GetSystemNames(system.SystemName);

                if (results == null)
                {
                    if (systemsNotFound.Contains(system))
                        continue;
                    system.Status = NameCheckStatus.Bad;
                    systemsNotFound.Add(system);
                    continue;
                }
                foreach (var result in results.Results)
                {
                    if (spanshResults.Contains(result.Name, StringComparer.InvariantCultureIgnoreCase) == false)
                        spanshResults.Add(result.Name);

                    if (result.Name.Contains(system.SystemName, StringComparison.InvariantCultureIgnoreCase))
                    {
                        system.Id64 = result.Id64;
                        system.Status = NameCheckStatus.Good;
                        system.X = result.X;
                        system.Y = result.Y;
                        system.Z = result.Z;
                        break;
                    }
                }
                if (system.Status == NameCheckStatus.Good)
                    continue;
                if (systemsNotFound.Contains(system))
                    continue;
                system.Status = NameCheckStatus.Bad;
                systemsNotFound.Add(system);
            }
            return systemsNotFound;
        }

        public async Task<SpanshSystemApiDump?> GetSystemDump(ulong id64)
        {
            var dump = await spanshClient.GetSystemDump(id64);

            if (dump == null || dump.System == null)
                return null;

            return dump;
        }

        public async Task<(bool, SpanshResponseBase?)> GenerateRoute(SpanshApiParameters apiParams, Action<string>? textUpdate)
        {
            switch (apiParams)
            {
                case ApiWorldTypeParameters worldParams:
                    var worldRoute = await spanshClient.GetApiRoute(worldParams, textUpdate) as ApiWorldTypeRoute;
                    if (worldRoute != null && CheckSpanshResponse(worldRoute))
                    {
                        GenerateRoute(worldRoute);
                        return (true, worldRoute);
                    }
                    break;
                case ApiExobiologyRouteParameters exoParams:
                    var exuRoute = await spanshClient.GetApiRoute(exoParams, textUpdate) as ApiExobiologyRoute;
                    if (exuRoute != null && CheckSpanshResponse(exuRoute))
                    {
                        GenerateRoute(exuRoute);
                        return (true, exuRoute);
                    }
                    break;
                case ApiRoadToRichesParameters r2rParams:
                    var r2rRoute = await spanshClient.GetApiRoute(r2rParams, textUpdate) as ApiRoadToRichesRoute;
                    if (r2rRoute != null && CheckSpanshResponse(r2rRoute))
                    {
                        GenerateRoute(r2rRoute);
                        return (true, r2rRoute);
                    }
                    return (false, r2rRoute);
                case ApiFleetCarrierRouteParameters fcParams:
                    var fcRoute = await spanshClient.GetApiRoute(fcParams, textUpdate) as ApiFleetCarrierRoute;
                    if (fcRoute != null && CheckSpanshResponse(fcRoute))
                    {
                        GenerateRoute(fcRoute);
                        return (true, fcRoute);
                    }
                    break;
                case ApiNeutronParameters neutronParams:
                    var neutronRoute = await spanshClient.GetApiRoute(neutronParams, textUpdate) as ApiNeutronRoute;
                    if (neutronRoute != null && CheckSpanshResponse(neutronRoute))
                    {
                        GenerateRoute(neutronRoute);
                        return (true, neutronRoute);
                    }
                    break;
                case ApiGalaxyRouteParameters galaxyParams:
                    var galaxyRoute = await spanshClient.GetApiRoute(galaxyParams, textUpdate) as ApiGalaxyPlotterRoute;
                    if (galaxyRoute != null && CheckSpanshResponse(galaxyRoute))
                    {
                        GenerateRoute(galaxyRoute);
                        return (true, galaxyRoute);
                    }
                    break;
                case ApiTouristRouteApiParameters touristParams:
                    var tourist = await spanshClient.GetApiRoute(touristParams, textUpdate) as ApiTouristRoute;
                    if (tourist != null && CheckSpanshResponse(tourist))
                    {
                        GenerateRoute(tourist);
                        return (true, tourist);
                    }
                    break;
                case ApiColonisationParameters colPamars:
                    var colonisationRoute = await spanshClient.GetApiRoute(colPamars, textUpdate) as ApiColonisationRoute;
                    if (colonisationRoute != null && CheckSpanshResponse(colonisationRoute))
                    {
                        GenerateRoute(colonisationRoute);
                        return (true, colonisationRoute);
                    }
                    break;
                case ApiTradePlannerParameters tradeParams:
                    var tradeRoute = await spanshClient.GetApiRoute(tradeParams, textUpdate) as ApiTradePlannerRoute;
                    if (tradeRoute != null && CheckSpanshResponse(tradeRoute))
                    {
                        GenerateRoute(tradeRoute);
                        return (true, tradeRoute);
                    }
                    break;
            }
            return (false, null);
        }

        internal static bool CheckSpanshResponse(SpanshResponseBase? response)
        {
            if (response == null || response.State != "completed" || response.Status != "ok")
                return false;
            return true;
        }

        internal bool GenerateRoute(SpanshResponseBase route)
        {
            if (route == null)
                return false;

            var container = SpanshRouteContainer.CreateFromApi(route, SelectedShipName);
            if (container == null || !container.HasValue)
                return false;
            Containers.Add(container);
            SetCurrentContainer(container);
            return true;
        }
    }
}
