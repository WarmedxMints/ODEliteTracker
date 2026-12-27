using System.Windows;

namespace ODEliteTracker.Models.Settings
{
    public sealed class SystemMapSettings
    {
        public bool ShowOrrery { get; set; }

        public bool ShowNames { get; set; } = true;

        /// <summary>Shows the whole system again whenever a body is added.</summary>
        public bool AutoFit { get; set; } = true;

        public GridSize GridSize { get; set; } = new()
        {
            GridLengths =
            [
                //Map - 0
                new(1, GridUnitType.Star),
                //Details - 1
                new(360, GridUnitType.Pixel),
            ]
        };

        public GridSize PlannerGridSize { get; set; } = new()
        {
            GridLengths =
            [
                //Map and build list - 0
                new(1, GridUnitType.Star),
                //Details - 1
                new(440, GridUnitType.Pixel),
                //Map - 2
                new(3, GridUnitType.Star),
                //Build list - 3
                new(2, GridUnitType.Star),
            ]
        };
    }
}
