using ODEliteTracker.Localisation;

namespace ODEliteTracker.Models.Galaxy
{
    public sealed record BoxelStarListItem(
        ulong SystemAddress,
        int SystemIndex,
        string Name,
        Position? StarPos,
        bool IsCurrent,
        bool IsVisited,
        bool IsUndiscoveredGap,
        double DistanceFromCurrentLy,
        bool IsFromNavRoute = false)
    {
        public string IndexDisplay => $"#{SystemIndex}";
        public string StatusDisplay => IsCurrent ? Loc.Get("CURRENT")
                                     : IsVisited ? Loc.Get("VISITED")
                                     : IsUndiscoveredGap ? Loc.Get("UNDISCOVERED")
                                     : IsFromNavRoute ? Loc.Get("NAV ROUTE")
                                     : Loc.Get("SPANSH");
        public string DistanceDisplay => (IsCurrent || IsUndiscoveredGap) ? "—" : $"{DistanceFromCurrentLy:F1} ly";
    }
}