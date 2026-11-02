using ODEliteTracker.Models;
using ODEliteTracker.Models.Spansh;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODMVVM.Helpers;
using System.Text.Json.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ODEliteTracker.ViewModels.ModelViews.Spansh
{
    public sealed class ApiTradePlannerStationVM
    {
        public ApiTradePlannerStationVM(ApiTradePlannerStation station) 
        {
            SystemName = station.System;
            StationName = station.Station;
            Position = new(new Models.Galaxy.Position(station.X, station.Y, station.Z));
            DistanceToArrival = station.DistanceToArrival;
            MarketId = station.MarketId;
            UpdateEpoch = station.MarketUpdatedAt;
        }

        public ApiTradePlannerStationVM(ApiTradePlannerStationVM vm)
        {
            SystemName = vm.SystemName;
            StationName = vm.StationName;
            Position = new(vm.Position.Position);
            DistanceToArrival = vm.DistanceToArrival;
            MarketId = vm.MarketId;
            UpdateEpoch = vm.UpdateEpoch;
            Type = vm.Type;
            PadSize = vm.PadSize;
        }

        public ApiTradePlannerStationVM(SpanshSystem system, SpanshStation station)
        {
            SystemName = system.Name;
            StationName = station.Name ?? string.Empty;
            Position = new(new Models.Galaxy.Position(system.Coords.X, system.Coords.Y, system.Coords.Z));
            DistanceToArrival = station.DistanceToArrival ?? 0;
            MarketId = station.Id;
            Type = station.Type?.Trim();
            UpdateEpoch = station.UpdateTime.ToUnixTimeSeconds();

            if (station.LandingPads == null)
                return;

            if (station.LandingPads.Large > 0)
            {
                PadSize = LandingPadSize.Large;
                return;
            }
            if (station.LandingPads.Medium > 0)
            {
                PadSize = LandingPadSize.Medium;
                return;
            }

            if (station.LandingPads.Small > 0)
            {
                PadSize = LandingPadSize.Small;
            }

            PadSize = LandingPadSize.None;
        }

        [JsonConstructor]
        public ApiTradePlannerStationVM()
        {
            SystemName = string.Empty;
            StationName = string.Empty;
            Position = new(new Models.Galaxy.Position());
        }
        public LandingPadSize PadSize { get; set; } = LandingPadSize.None;
        public string SystemName { get; set; }
        public string StationName { get; set; }
        public string? Type { get; set; }
        public SystemPositionVM Position { get; set; }
        public double DistanceToArrival { get; set; } 
        public ulong MarketId { get; set; }
        public long UpdateEpoch { get; set; }
        [JsonIgnore]
        public string LastUpdate => EliteHelpers.EpochToString(UpdateEpoch);
        [JsonIgnore]
        public string DistanceToArrivalString => $"{DistanceToArrival:N0} ls";
        [JsonIgnore]
        public string? StationImage
        {
            get
            {
                if (string.IsNullOrEmpty(Type))
                    return null;

                return Type switch
                {
                    "Drake-Class Carrier" => "/Assets/Icons/SmallStations/Fleet Carrier.png",
                    "Orbis Starport" => "/Assets/Icons/SmallStations/Orbis_sm.png",
                    "Outpost" => "/Assets/Icons/SmallStations/Outpost_sm.png",
                    "Ocellus Starport" => "/Assets/Icons/SmallStations/Ocellus_sm.png",
                    "Dockable Planet Station" or "Planetary Outpost" or "Planetary Port" => "/Assets/Icons/SmallStations/SurfacePort.png",
                    "Settlement" => "/Assets/Icons/SmallStations/Settlement.png",
                    "Mega Ship" => "/Assets/Icons/SmallStations/Mega-Ship_Icon.png",
                    "Space Construction Depot" or "Planetary Construction Depot" => "/Assets/Icons/SmallStations/ConstructionDepot",
                    "Asteroid Base" => "/Assets/Icons/SmallStations/Asteroid.png",
                    "Dodec Starport" => "/Assets/Icons/SmallStations/Dodec.png",
                    _ => "/Assets/Icons/SmallStations/Coriolis_sm.png",
                };
            }
        }
    }
}
