using EliteJournalReader;
using ODEliteTracker.Models.History;
using System.Windows;

namespace ODEliteTracker.Models.Settings
{
    public enum HistoryTimeSpan
    {
        All,
        LastHour,
        LastDay,
        LastWeek,
        LastMonth,
        LastSixMonths,
        LastYear
    }

    public sealed class HistoryViewSettings
    {
        /// <summary>Hidden rather than shown, so events added by game updates appear without the user doing anything.</summary>
        public HashSet<JournalTypeEnum> HiddenEvents { get; set; } = [.. HistoryEvents.HiddenByDefault];

        public HistoryTimeSpan TimeSpan { get; set; } = HistoryTimeSpan.All;

        public GridSize GridSize { get; set; } = GetDefaultGridSize();

        public static GridSize GetDefaultGridSize() => new()
        {
            GridLengths =
            [
                //Journal log - 0
                new(2, GridUnitType.Star),
                //App log and notifications - 1
                new(1, GridUnitType.Star),
                //App log - 2
                new(1, GridUnitType.Star),
                //Notifications - 3
                new(1, GridUnitType.Star),
            ]
        };
    }
}
