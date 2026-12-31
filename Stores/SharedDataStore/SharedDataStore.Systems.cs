using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Database;
using ODEliteTracker.Extensions;
using ODEliteTracker.Helpers;
using ODEliteTracker.Managers;
using ODEliteTracker.Models;
using ODEliteTracker.Models.BGS;
using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.EventArgs;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Market;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Models.Ship;
using ODEliteTracker.Models.Spansh;
using ODEliteTracker.Notifications;
using ODEliteTracker.Notifications.ScanNotification;
using ODEliteTracker.Services;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;
using ODMVVM.Helpers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows;
using Station = ODEliteTracker.Models.Galaxy.Station;

namespace ODEliteTracker.Stores
{
    public sealed partial class SharedDataStore
    {
        /// <summary>The name and ID of a carrier, or null if its signal has not been seen.</summary>
        internal string? GetCarrierName(string id) => carrierNames.GetValueOrDefault(id);

        private void ProcessFSSSignal(FSSSignalDiscoveredEvent.FSSSignalDiscoveredEventArgs fss)
        {
            if ((!string.Equals("Outpost", fss.SignalType) || fss.IsStation == false) && string.IsNullOrEmpty(fss.SignalName))
                return;

            switch (fss.SignalType)
            {
                case "FleetCarrier":
                    var id = fss.SignalName.Split(' ').Last();

                    if (carrierNames.ContainsKey(id))
                    {
                        carrierNames[id] = fss.SignalName;
                        return;
                    }

                    _ = carrierNames.TryAdd(id, fss.SignalName);
                    break;
                case "SquadronCarrier":
                    var ids = fss.SignalName.Split('|').Last().Trim();

                    if (carrierNames.ContainsKey(ids))
                    {
                        carrierNames[ids] = fss.SignalName;
                        return;
                    }

                    _ = carrierNames.TryAdd(ids, fss.SignalName);
                    break;

                case "StationAsteroid":
                case "StationBernalSphere":
                case "StationCoriolis":
                case "StationDodec":
                case "StationMegaShip":
                case "StationONeilCylinder":
                case "StationONeilOrbis":
                    if (stationTypes.ContainsKey(fss.SignalName))
                        return;

                    stationTypes.TryAdd(fss.SignalName, EliteJournalReaderHelpers.FSSStationTypeToName(fss.SignalType));
                    break;
                case "Outpost":
                    if (stationTypes.ContainsKey(fss.SignalName))
                        return;

                    stationTypes.TryAdd(fss.SignalName, "Outpost");
                    break;

            }
        }

        public void RecordSystemVisit(ulong systemAddress, DateTime timestampUtc)
        {
            if (systemAddress == 0)
                return;

            _visitTimestamps.AddOrUpdate(
                systemAddress,
                static (_, ts) => ts,
                static (_, existing, ts) => ts < existing ? ts : existing,
                timestampUtc);
        }

        private void SystemNotification(string name, string[] fields)
        {
            if (IsLive == false)
                return;

            var args = new NotificationArgs(name, fields, NotificationOptions.System);
            notificationService.ShowBasicNotification(args);
        }

        private void UpdateCurrentSystem(StarSystem? starSystem)
        {
            if (CurrentSystem != null && starSystem != null && starSystem.Address == CurrentSystem.Address && !CurrentSystem.DataChanged(starSystem))
            {
                //Nothing to do here
                return;
            }

            SetCurrentSystem(starSystem == null ? null : AddSystem(starSystem));
        }

        private void SetCurrentSystem(StarSystem? starSystem)
        {
            CurrentSystem = starSystem;

            if (IsLive == false)
            {
                //No need to trigger events if parsing history
                return;
            }

            if (CurrentSystem != null)
                foreach (var body in CurrentSystem.Bodies.Values)
                    body.GetExoPredictions(DateTime.UtcNow, codexStore);
            CurrentSystemChanged?.Invoke(this, CurrentSystem);
        }

        private StarSystem AddSystem(StarSystem starSystem)
        {
            if (systems.TryGetValue(starSystem.Address, out var system))
            {
                system.UpdateSystem(starSystem);
                return system;
            }

            systems.TryAdd(starSystem.Address, starSystem);
            return starSystem;
        }

        private void UpdateCurrentBody_Station(string? text)
        {
            if (string.IsNullOrEmpty(text) == false)
            {
                text = text.Replace("$EXT_PANEL_ColonisationShip;", "Colonisation Ship -");
            }
            CurrentBody_Station = text;
            if (IsLive)
                CurrentBody_StationChanged?.Invoke(this, CurrentBody_Station);
        }

        private void AddFactions(IEnumerable<Faction>? factions)
        {
            if (factions != null && factions.Any())
            {
                foreach (var faction in factions)
                {
                    this.factions.TryAdd(faction.Name, new(faction.Name, faction.Government, faction.Allegiance));
                }
            }
        }

        internal async Task<(bool systemUpdated, bool bodiesUpdated)> UpdateSystemFromAPIDump(StarSystem starSystem)
        {
            var apiSystem = await spanshClient.GetSystemDump(starSystem.Address);
            if (apiSystem == null || apiSystem.System == null)
            {
                return (false, false);
            }

            var ret = starSystem.UpdateFromSpanshDump(apiSystem.System);

            if (IsLive)
            {
                if (ret.systemUpdated)
                    SystemUpdated?.Invoke(this, new(JournalTypeEnum.Unknown, starSystem));
                if (ret.bodiesUpdated)
                    SystemBodiesUpdated?.Invoke(this, starSystem);
            }
            return ret;
        }

        internal async Task<(bool systemUpdated, bool bodiesUpdated)> UpdateSystemFromAPI(StarSystem starSystem)
        {
            var apiSystem = await spanshClient.GetSpanshSystem(starSystem.Address);
            starSystem.LastAPICheck = DateTime.UtcNow;
            if (apiSystem == null || apiSystem.System == null)
            {
                return (false, false);
            }

            var ret = starSystem.UpdateFromSpansh(apiSystem.System);

            if (IsLive)
            {
                if (ret.systemUpdated)
                    SystemUpdated?.Invoke(this, new(JournalTypeEnum.Unknown, starSystem));
                if (ret.bodiesUpdated)
                    SystemBodiesUpdated?.Invoke(this, starSystem);
            }
            return ret;
        }

        private void FireBodyUpdated(JournalTypeEnum type, SystemBody body)
        {
            if (!IsLive)
                return;

            BodyUpdated?.Invoke(this, new(type, body));
        }

        private void SetNavRoute(NavigationRoute? route)
        {
            if (route == null)
            {
                // A new list, as the views could still be reading the last one
                currentRoute = [];
                CurrentRouteChanged?.Invoke(this, currentRoute);
                return;
            }

            var routeSystems = new List<StarSystem>();

            foreach (var routeSys in route.Route)
            {
                if (systems.TryGetValue(routeSys.SystemAddress, out var system))
                {
                    system.UpdateFromNavRoute(routeSys);
                    routeSystems.Add(system);
                    continue;
                }
                var newSystem = new StarSystem(routeSys);
                systems.TryAdd(newSystem.Address, newSystem);
                routeSystems.Add(newSystem);
            }
            currentRoute = routeSystems;
            CurrentRouteChanged?.Invoke(this, currentRoute);
        }

        public NavigationRoute? GetNavRoute() => journalManager.ReadNavRouteJson(currentCommanderId);

        internal void CheckRoute()
        {
            if (IsLive && currentRoute != null && currentRoute.Count > 0)
            {
                CurrentRouteChanged?.Invoke(this, currentRoute);
                return;
            }
            var route = journalManager.ReadNavRouteJson(settings.SelectedCommanderID);

            if (route == null || route.Route.Any() == false)
            {
                SetNavRoute(null);
                return;
            }
            SetNavRoute(route);
        }
    }
}
