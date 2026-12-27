using System.Windows;

namespace ODEliteTracker.Models.Settings
{
    public sealed class SystemMapSettings
    {
        private const double DetailsWidth = 440;
        private const double OldDetailsWidth = 360;

        public bool ShowOrrery { get; set; }

        public bool ShowNames { get; set; } = true;

        /// <summary>Shows the whole system again whenever a body is added.</summary>
        public bool AutoFit { get; set; } = true;

        /// <summary>Only on the orrery.</summary>
        public bool ShowDistanceRings { get; set; } = true;

        /// <summary>Off, the map has all of the space.</summary>
        public bool ShowDetails { get; set; } = true;

        /// <summary>Puts the bodies worth going to in a quick order to fly between.</summary>
        public bool PlanRoute { get; set; }

        /// <summary>Next to the map: the details, or the bodies worth going to.</summary>
        public int SelectedTab { get; set; }

        public GridSize GridSize { get; set; } = new()
        {
            GridLengths =
            [
                //Map - 0
                new(1, GridUnitType.Star),
                //Details - 1
                new(DetailsWidth, GridUnitType.Pixel),
            ]
        };

        /// <summary>The details were narrower up to 2.0.1. Dragging the splitter doesn't leave them at exactly that, so this is only for those who never have.</summary>
        public void UpdateDefaults()
        {
            if (GridSize.GridLengths is { Count: > 1 } lengths && lengths[1] == new GridLength(OldDetailsWidth, GridUnitType.Pixel))
                lengths[1] = new(DetailsWidth, GridUnitType.Pixel);
        }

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
