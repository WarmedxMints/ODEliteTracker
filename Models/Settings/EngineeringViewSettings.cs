using System.Windows;

namespace ODEliteTracker.Models.Settings
{
    public sealed class EngineeringViewSettings
    {
        public GridSize GridSize { get; set; } = GetDefaultGridSize();
        public int SelectedTab { get; set; }

        public static GridSize GetDefaultGridSize() => new()
        {
            GridLengths =
            [
                //Wishlist - 0
                new(1, GridUnitType.Star),
                //Materials - 1
                new(1, GridUnitType.Star),
            ]
        };
    }
}
