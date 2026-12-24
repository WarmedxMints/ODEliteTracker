using ODEliteTracker.Database.DTOs;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Colonisation;
using ODMVVM.Colonisation;

namespace ODEliteTracker.ViewModels.ModelViews.Colonisation
{
    /// <summary>A system in the route finder's bucket.</summary>
    public sealed class RouteBucketSystemVM(RouteBucketSystemDTO system)
    {
        /// <summary>Has every system until its first station is finished.</summary>
        public const string ConstructionFaction = "Brewer Corporation";

        public RouteBucketSystemDTO System { get; } = system;
        public ColonyRouteStar Star { get; } = new(system.SystemAddress, system.SystemName, system.X, system.Y, system.Z);
        public string Name => System.SystemName;
        public string StarClass => System.StarClass;
        public string Source => System.Source switch
        {
            RouteBucketSource.NavRoute => Loc.Get("Plot"),
            RouteBucketSource.Journal => Loc.Get("Journal"),
            RouteBucketSource.Edsm => "EDSM",
            _ => "Spansh",
        };
        /// <summary>How far it is from the straight line between the start and the target.</summary>
        public double FromLine { get; set; }
        public double FromStart { get; set; }

        /// <summary>From Spansh, EDSM or the journals, whichever has it further along.</summary>
        public RouteBucketColony Colony { get; private set; }
        public string ControllingFaction { get; private set; } = string.Empty;
        /// <summary>The factions a claim can be bought from.</summary>
        public IReadOnlyList<string> ClaimFactions { get; private set; } = [];
        /// <summary>It can't be part of a route.</summary>
        public bool IsLeftOut { get; set; }
        /// <summary>Why the game doesn't allow a claim there, or empty.</summary>
        public string ClosedText { get; } = ClosedSystems.GetDescription(system.SystemAddress);
        public string ColonyText => Colony switch
        {
            RouteBucketColony.None when ClosedText.Length > 0 => ClosedText,
            RouteBucketColony.Unfinished => Loc.Get("Unfinished"),
            RouteBucketColony.Colonised => ControllingFaction.Length > 0 ? ControllingFaction : Loc.Get("Colonised"),
            _ => string.Empty,
        };

        /// <param name="journalFaction">The controlling faction the last time the user was there.</param>
        /// <returns>True when that changed anything.</returns>
        public bool UpdateColony(string? journalFaction)
        {
            var before = (Colony, ControllingFaction);
            var journal = string.IsNullOrEmpty(journalFaction) ? RouteBucketColony.None
                        : journalFaction == ConstructionFaction ? RouteBucketColony.Unfinished
                        : RouteBucketColony.Colonised;

            Colony = System.Colony > journal ? System.Colony : journal;
            ControllingFaction = Colony != RouteBucketColony.Colonised ? string.Empty
                               : System.Colony == RouteBucketColony.Colonised ? System.ControllingFaction
                               : journalFaction!;
            ClaimFactions = System.Colony == RouteBucketColony.Colonised ? System.ClaimFactions.Split('\n', StringSplitOptions.RemoveEmptyEntries) : [];
            // A colony always has a station, even when nobody has reported it
            if (ClaimFactions.Count == 0 && ControllingFaction.Length > 0)
                ClaimFactions = [ControllingFaction];
            return before != (Colony, ControllingFaction);
        }
    }

    /// <summary>One hop of a route that was found.</summary>
    public sealed record FoundRouteHopVM(int Number, ulong Address, string Name, string StarClass, string Colony, double Distance, double ToTarget)
    {
        public string DistanceText => Number == 0 ? string.Empty : $"{Distance:N3} ly";
    }

    public sealed class FoundRouteVM(ColonyRoute route, string name, IReadOnlyList<FoundRouteHopVM> hops)
    {
        public ColonyRoute Route { get; } = route;
        public string Name { get; } = name;
        public string Description { get; } = Loc.Format($"{route.Hops} hops, longest {route.LongestHop:N3} ly, {route.Length:N2} ly in all");
        public IReadOnlyList<FoundRouteHopVM> Hops { get; } = hops;
    }

    public sealed record RouteGapVM(ColonyRouteGap Gap)
    {
        public string From => Gap.From.Name;
        public string To => Gap.To.Name;
        public double Distance => Gap.Distance;
        public int Hops => Gap.Hops;
        public double SearchRadius => Gap.SearchRadius;
    }
}
