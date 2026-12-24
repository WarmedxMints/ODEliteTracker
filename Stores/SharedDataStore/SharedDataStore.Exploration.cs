using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Database;
using ODEliteTracker.Extensions;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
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
        #region Carto
        internal ulong GetEstimatedBaseCartoValue()
        {
            var ret = 0Ul;
            foreach (var system in systems.Values)
            {
                if (system.Address == CurrentSystem?.Address
                    || !system.HasBodyScansAfterDate(settings.ExplorationViewSettings.IgnoredCartoDate)
                    || ignoredCartoSystems.ContainsKey(system.Address))
                    continue;
                ret += system.GetCommanderCartoValue(settings.ExplorationViewSettings.IgnoredCartoDate);
            }

            return ret;
        }

        internal List<StarSystem> GetUnsoldCartoSystems()
        {
            var ret = systems.Values.Where(system => !ignoredCartoSystems.ContainsKey(system.Address) && system.HasUnsold && system.GetCommanderCartoValue(settings.ExplorationViewSettings.IgnoredCartoDate) > 0);

            return [.. ret];
        }

        internal List<StarSystem> GetSoldCartoSystems()
        {
            var ret = systems.Values.Where(x => x.HasSold);

            return [.. ret];
        }

        internal List<StarSystem> GetLostCartoSystems()
        {
            var ret = systems.Values.Where(x => x.HasLost);

            return [.. ret];
        }
        #endregion

        #region Exo 
        internal long GetEstimatedBaseExoValue()
        {
            return systems.Values.Where(x => x.Address != CurrentSystem?.Address && x.HasUnsoldExo(settings.ExoViewSettings.IgnoredExoDate))
                                 .SelectMany(x => x.Bodies.Values)
                                 .Where(x => x.HasUnsoldExo(settings.ExoViewSettings.IgnoredExoDate))
                                 .SelectMany(x => x.OrganicScanItems ?? [])
                                 .Where(x => x.ScanTime >= settings.ExoViewSettings.IgnoredExoDate && x.DataState == DataState.Unsold)
                                 .Sum(x => x.TotalValue);
        }
        public List<StarSystem> GetSystemsWithExoData()
        {
            return [.. systems.Values.Where(x => x.HasScannedExo)];
        }

        private void TriggerBioUpdatedIfLive(OrganicScanItem knownBio, bool fromCodex = false)
        {
            if (!fromCodex)
                SetCurrentBio(knownBio);

            if (IsLive == false)
                return;
            knownBio.Body.UpdateBioMinMaxValue();
            OnBioDataUpdated?.Invoke(this, knownBio);

            if (fromCodex && onFootForNotification || knownBio.Info is null)
                return;
            notificationService.ShowExoBioNotification(knownBio);

        }

        private void CheckCurrentBioRange(StatusFileEvent e)
        {
            if (!IsLive)
                return;
            if (string.IsNullOrEmpty(e.BodyName))
            {
                CurrentBioItem = null;
                return;
            }

            if (CurrentBioItem?.Info is null || CurrentBioItem.ScanStage <= OrganicScanStage.Codex)
                return;

            var colonyRange = CurrentBioItem.Info.ColonyRange;

            foreach (var scan in CurrentBioItem.ScanLocations)
            {
                scan.Distance = MathsHelpers.DistanceBetweenLongLats(scan.Latitude, scan.Longitude, e.Latitude, e.Longitude, e.PlanetRadius);

                var newState = scan.Distance >= colonyRange ? ScanNotificationState.FarEnough : ScanNotificationState.TooClose;

                scan.DistanceState = newState;
            }

            if (!settings.ExoViewSettings.NotificationOptions.HasFlag(ExoNotificationOptions.Distance))
                return;

            var locations = CurrentBioItem.ScanLocations.Where(x => x.ScanStage > OrganicScanStage.Codex);

            if (locations.All(x => x.HasPos && x.DistanceState == ScanNotificationState.FarEnough)
                && CurrentBioItem.NotificationState == ScanNotificationState.TooClose)
            {
                CurrentBioItem.NotificationState = ScanNotificationState.FarEnough;
                notificationService.ShowExoBioNotification(CurrentBioItem, Loc.Get("Minimum Distance Travelled"));
                return;
            }

            if (locations.Any(x => x.HasPos && x.DistanceState == ScanNotificationState.TooClose)
                && CurrentBioItem.NotificationState == ScanNotificationState.FarEnough)
            {
                CurrentBioItem.NotificationState = ScanNotificationState.TooClose;
                notificationService.ShowExoBioNotification(CurrentBioItem, Loc.Get("Moved Too Close To Scans"));
            }
        }

        private void SetCurrentBio(OrganicScanItem scanItem)
        {
            if (scanItem.ScanStage == OrganicScanStage.Analyse)
            {
                CurrentBioItem = null;
                return;
            }
            //If we've scanned something new without finishing the last item
            //then clear the scan locations
            if (CurrentBioItem != scanItem && CurrentBioItem?.ScanStage < OrganicScanStage.Analyse)
            {
                CurrentBioItem.ScanLocations.RemoveAll(x => x.ScanStage >= OrganicScanStage.Codex);
                CurrentBioItem.NotificationState = ScanNotificationState.TooClose;
            }
            CurrentBioItem = scanItem;
        }
        #endregion

        #region Ignored Systems Methods
        internal bool AddIngoredCartoSystem(StarSystemVM vm)
        {
            if (ignoredCartoSystems.TryAdd(vm.Address, vm.Name))
            {
                databaseProvider.AddIgnoreSystem(vm.Address, vm.Name, settings.SelectedCommanderID);
                return true;
            }

            return false;
        }

        internal bool RemoveIgnoredCartoSystem(IgnoredSystemVM vm)
        {
            if (ignoredCartoSystems.ContainsKey(vm.Address))
            {
                ignoredCartoSystems.Remove(vm.Address);
                databaseProvider.RemoveIgnoreSystem(vm.Address, settings.SelectedCommanderID);
                return true;
            }

            return false;
        }

        internal List<IgnoredSystem> GetIgnoredSystems()
        {
            return databaseProvider.GetIgnoredCartoSystems(settings.SelectedCommanderID);
        }
        #endregion
    }
}
