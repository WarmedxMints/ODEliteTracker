using EliteJournalReader;

namespace ODEliteTracker.Helpers
{
    public static class EliteJournalReaderHelpers
    {
        public static string LandPadText(this EliteJournalReader.LandingPads landingPads)
        {
            if (landingPads.Large > 0)
            {
                return "Pad Size : Large";
            }
            if (landingPads.Medium > 0)
            {
                return "Pad Size : Medium";
            }

            return "Pad Size : Small";
        }

        /// <summary>Docking aboard someone else's ship can be logged with a blank station name and no other details.</summary>
        public static bool HasStationDetails(this EliteJournalReader.Events.DockedEvent.DockedEventArgs docked) => !string.IsNullOrEmpty(docked.StationName);

        public static string StationTypeText(string stationType)
        {
            return stationType switch
            {
                "AsteroidBase" => "Asteroid Base",
                "Coriolis" or "Orbis" or "Outpost" or "Ocellus" => stationType,
                "OutpostScientific" => "Scientific Outpost",
                "SurfaceStation" => "Surface Port",
                "FleetCarrier" => "Fleet Carrier",
                "OnFootSettlement" => "Odyssey Settlement",
                "MegaShip" => "Mega Ship",
                "MegaShipCivilian" => "Civilian Mega Ship",
                "CraterOutpost" => "Crater Port",
                "CraterPort" => "Crater Port",
                "PlanetaryConstructionDepot" => "Surface Construction Depot",
                "SpaceConstructionDepot" => "Orbital Construction Depot",
                _ => stationType,
            };
        }

        public static string FSSStationTypeToName(string stationType)
        {
            return stationType switch
            {
                "StationAsteroid" => "Asteroid Base",
                "StationBernalSphere" or
                "StationONeilCylinder" => "Ocellus",
                "StationCoriolis" => "Coriolis",
                "StationDodec" => "Dodec",
                "StationMegaShip" => "Mega Ship",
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
                DockingDeniedReason.NoSpace => "No Free Landing Pads",
                DockingDeniedReason.TooLarge => "Ship Too Large",
                DockingDeniedReason.Hostile => "Hostile Faction",
                DockingDeniedReason.Offences => "Wanted By Faction",
                DockingDeniedReason.Distance => "Too Far From Station",
                DockingDeniedReason.ActiveFighter => "Ship Launcher Fighter Deployed",
                DockingDeniedReason.NoReason => "No Reason Given",
                DockingDeniedReason.RestrictedAccess => "Insufficient Docking Access",
                DockingDeniedReason.JumpImminent => "Jump Imminent",
                DockingDeniedReason.DockingUnavliable => "Docking Unavliable",
                _ => "Unknown",
            };
        }
    }
}