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
        public string StatusDisplay => IsCurrent ? "CURRENT"
                                     : IsVisited ? "VISITED"
                                     : IsUndiscoveredGap ? "UNDISCOVERED"
                                     : IsFromNavRoute ? "NAV ROUTE"
                                     : "SPANSH";
        public string DistanceDisplay => (IsCurrent || IsUndiscoveredGap) ? "—" : $"{DistanceFromCurrentLy:F1} ly";
    }
}