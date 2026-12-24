using EliteJournalReader;
using ODEliteTracker.Localisation;

namespace ODEliteTracker.Helpers
{
    public static class EliteJournalReaderHelpers
    {
        public static string LandPadText(this EliteJournalReader.LandingPads landingPads)
        {
            if (landingPads.Large > 0)
            {
                return Loc.Get("Pad Size : Large");
            }
            if (landingPads.Medium > 0)
            {
                return Loc.Get("Pad Size : Medium");
            }

            return Loc.Get("Pad Size : Small");
        }

        /// <summary>Docking aboard someone else's ship can be logged with a blank station name and no other details.</summary>
        public static bool HasStationDetails(this EliteJournalReader.Events.DockedEvent.DockedEventArgs docked) => !string.IsNullOrEmpty(docked.StationName);

        public static string StationTypeText(string stationType)
        {
            return stationType switch
            {
                "AsteroidBase" => Loc.Later("Asteroid Base"),
                "Coriolis" or "Orbis" or "Outpost" or "Ocellus" => stationType,
                "OutpostScientific" => Loc.Later("Scientific Outpost"),
                "SurfaceStation" => Loc.Later("Surface Port"),
                "FleetCarrier" => Loc.Later("Fleet Carrier"),
                "OnFootSettlement" => Loc.Later("Odyssey Settlement"),
                "MegaShip" => Loc.Later("Mega Ship"),
                "MegaShipCivilian" => Loc.Later("Civilian Mega Ship"),
                "CraterOutpost" => Loc.Later("Crater Port"),
                "CraterPort" => Loc.Later("Crater Port"),
                "PlanetaryConstructionDepot" => Loc.Later("Surface Construction Depot"),
                "SpaceConstructionDepot" => Loc.Later("Orbital Construction Depot"),
                _ => stationType,
            };
        }

        public static string FSSStationTypeToName(string stationType)
        {
            return stationType switch
            {
                "StationAsteroid" => Loc.Later("Asteroid Base"),
                "StationBernalSphere" or
                "StationONeilCylinder" => "Ocellus",
                "StationCoriolis" => "Coriolis",
                "StationDodec" => "Dodec",
                "StationMegaShip" => Loc.Later("Mega Ship"),
                "StationONeilOrbis" => "Orbis",
                _ => stationType,
            };
        }

        public static string DockingDeniedReasonToString(string reason)
        {
            if (Enum.TryParse<DockingDeniedReason>(reason, out var denied))
            {
                return DockingDeniedReasonToString(denied);
            }
            return reason;
        }

        public static string DockingDeniedReasonToString(DockingDeniedReason reason)
        {
            return reason switch
            {
                DockingDeniedReason.NoSpace => Loc.Get("No Free Landing Pads"),
                DockingDeniedReason.TooLarge => Loc.Get("Ship Too Large"),
                DockingDeniedReason.Hostile => Loc.Get("Hostile Faction"),
                DockingDeniedReason.Offences => Loc.Get("Wanted By Faction"),
                DockingDeniedReason.Distance => Loc.Get("Too Far From Station"),
                DockingDeniedReason.ActiveFighter => Loc.Get("Ship Launched Fighter Deployed"),
                DockingDeniedReason.NoReason => Loc.Get("No Reason Given"),
                DockingDeniedReason.RestrictedAccess => Loc.Get("Insufficient Docking Access"),
                DockingDeniedReason.JumpImminent => Loc.Get("Jump Imminent"),
                DockingDeniedReason.DockingUnavliable => Loc.Get("Docking Unavailable"),
                _ => Loc.Get("Unknown"),
            };
        }
    }
}