using ODEliteTracker.Controls.Exploration;

namespace ODEliteTracker.Models.Settings
{
    public sealed class BoxelMapSettings
    {
        public AutoCopyMode AutoCopyMode { get; set; } = AutoCopyMode.None;
        public BoxelStarFilterMode StarFilterMode { get; set; } = BoxelStarFilterMode.All;
        public BoxelStarSortMode StarSortMode { get; set; } = BoxelStarSortMode.Distance;
        public bool ShowRouteLines { get; set; } = true;
        public bool ShowVisitedStars { get; set; } = true;
        public bool ShowUnvisitedStars { get; set; } = true;
        public bool ShowStarLabels { get; set; } = true;
        public bool ShowGridLines { get; set; } = true;
        public bool ThreeDMap { get; set; } = true;
        public bool ShowJumpRange { get; set; }
        public bool UseCustomJumpRange { get; set; }
        public double CustomJumpRange { get; set; }
        public bool IsOptionsPanelOpen { get; set; } = true;
        public bool ShowNeighbourBoxels { get; set; }
        public bool UseYSlice { get; set; }
        public double MinSliceY { get; set; } = -100;
        public double MaxSliceY { get; set; } = 100;
        public List<char> EnabledMassCodes { get; set; } = ['A', 'B', 'C', 'D', 'E', 'F', 'G', 'H'];
        public int SelectedTab { get; set; }
        public bool IsRightPanelOpen { get; set; }
        public RegionMapZoomMode RegionZoomMode { get; set; } = RegionMapZoomMode.Galaxy;
        public bool OnlyShowContainedNeighbourBoxels { get; set; }
        public BoxelHeatmapMode HeatmapMode { get; set; }
        public BoxelAutoCopyMode BoxelAutoCopyMode { get; set; }
    }
}