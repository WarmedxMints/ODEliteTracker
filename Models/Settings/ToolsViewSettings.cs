using System.Windows;

namespace ODEliteTracker.Models.Settings
{
    public sealed class ToolsViewSettings
    {
        public GridSize GridSize { get; set; } = GetDefaultGridSize();

        public static GridSize GetDefaultGridSize() => new()
        {
            GridLengths =
            [
                //Tools - 0
                new(750),
                //Logs - 1
                new(1, GridUnitType.Star),
            ]
        };
    }
}
