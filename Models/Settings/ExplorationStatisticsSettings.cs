using System.Windows;

namespace ODEliteTracker.Models.Settings
{
    public enum StatisticsRange
    {
        Today,
        LastWeek,
        LastMonth,
        ThisYear,
        AllTime,
        Custom
    }

    public sealed class ExplorationStatisticsSettings
    {
        public StatisticsRange Range { get; set; } = StatisticsRange.LastMonth;
        /// <summary>The custom start, in UTC.</summary>
        public DateTime From { get; set; }
        /// <summary>The custom end, in UTC. Null keeps it at the present.</summary>
        public DateTime? To { get; set; }

        public GridSize GridSize { get; set; } = GetDefaultGridSize();

        public static GridSize GetDefaultGridSize() => new()
        {
            GridLengths =
            [
                //Planets and stars - 0
                new(1.2, GridUnitType.Star),
                //Biology and the tabs - 1
                new(0.85, GridUnitType.Star),
                //Locations - 2
                new(1.15, GridUnitType.Star),
                //Planets - 3
                new(1.7, GridUnitType.Star),
                //Stars - 4
                new(1, GridUnitType.Star),
                //Biology - 5
                new(1, GridUnitType.Star),
                //Tabs - 6
                new(1, GridUnitType.Star),
            ]
        };
    }
}
