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
using ODEliteTracker.Localisation;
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
        private void ClearAllVehiclePins()
        {
            ParkedShipPin = null;
            SetSrvPins(new Dictionary<long, RadarVehiclePin>());
            ParkedNomadPin = null;
            _nomadId = 0;
        }

        private void SetSrvPins(IReadOnlyDictionary<long, RadarVehiclePin> pins)
        {
            if (pins.Count == 0 && _parkedSrvPins.Count == 0)
                return;
            _parkedSrvPins = pins;
            if (IsLive)
                RadarVehiclePinUpdated.Invoke(this, null);
        }

        private void ParkSrv(long id)
        {
            var isRhino = string.Equals(srvTypes.GetValueOrDefault(id), "mev_rhino", StringComparison.OrdinalIgnoreCase);
            SetSrvPins(new Dictionary<long, RadarVehiclePin>(_parkedSrvPins)
            {
                [id] = new(latitude, longitude, isRhino ? Loc.Get("RHINO") : Loc.Get("SRV"))
            });
        }

        private void UnparkSrv(long id)
        {
            if (_parkedSrvPins.ContainsKey(id))
                SetSrvPins(_parkedSrvPins.Where(x => x.Key != id).ToDictionary());
        }

        private static bool HasValidCoords(double lat, double lon) =>
             Math.Abs(lat) > 0.001 || Math.Abs(lon) > 0.001;

        private bool IsNomadEvent(long? eventId) =>
            _nomadId > 0 && eventId.HasValue && eventId.Value == _nomadId;

        private void GetShipCargo()
        {
            //The file has the captain's cargo
            if (crew.AboardOtherShip)
                return;

            var cargo = journalManager.GetCargo();

            if (cargo != null && cargo.Vessel.Equals("Ship", StringComparison.OrdinalIgnoreCase) && CurrentShipInfo != null)
            {
                CurrentShipInfo.Cargo = [.. cargo.Inventory.Select(x =>
                        {
                            return new ShipCargo((string.IsNullOrEmpty(x.Name_Localised) ? x.Name : x.Name_Localised).ToTitleCase(), x.Count, x.Name);
                        })];

                if (CurrentShipCargo != null)
                {
                    ShipCargoUpdatedEvent?.Invoke(this, CurrentShipInfo);
                }
            }
        }

        private void UpdateShips(LoadoutEvent.LoadoutEventArgs loadout)
        {
            if (commandersShips.TryGetValue(loadout.ShipID, out ShipInfo? value))
            {
                value.Update(loadout);
                CurrentShipInfo = value;
                return;
            }

            var ship = new ShipInfo(loadout);
            CurrentShipInfo = ship;
            commandersShips.TryAdd(loadout.ShipID, ship);
        }

        private SystemDestination? CurrentDestination;

        private bool onFootForNotification;

        private bool inMainShip;

        private bool inSRV;

        public void JournalManager_OnStatusFileUpdate(object? sender, StatusFileEvent e)
        {
            if (!IsLive || e.CommanderId != settings.SelectedCommanderID)
                return;
            inMainShip = e.Flags.HasFlag(StatusFlags.InMainShip);
            inSRV = e.Flags.HasFlag(StatusFlags.InSRV);
            onFootForNotification = e.Flags2.HasFlag(MoreStatusFlags.OnFoot);
            latitude = e.Latitude;
            longitude = e.Longitude;

            CheckCurrentBioRange(e);
            SurfaceStatusUpdated.Invoke(this, e);

            if (!e.Flags.HasFlag(StatusFlags.InMainShip))
                return;

            onFoot = false;
            if (e.Destination != CurrentDestination)
            {
                CurrentDestination = new(e.Destination);
                DestinationUpdated?.Invoke(this, CurrentDestination);
            }
            if (CurrentShipInfo == null || crew.AboardOtherShip)
                return;

            if (CurrentShipInfo.UpdateFromStatus(e))
                ShipStatsUpdated?.Invoke(this, CurrentShipInfo);
        }
    }
}
