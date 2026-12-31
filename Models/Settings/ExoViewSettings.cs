
using System.Windows;

namespace ODEliteTracker.Models.Settings
{
    public sealed class ExoViewSettings
    {
        public GridSize ExoDataGridSize { get; set; } = new()
        {
            GridLengths =
           [
                //UnsoldExo Left - 0
                new(500, GridUnitType.Pixel),
                //Unsold Exo Right - 1
                new(1, GridUnitType.Star),
                //Sold Exo Left - 2
                new(500, GridUnitType.Pixel),
                //Sold Exo Right - 3
                new(1, GridUnitType.Star),
                //Lost Exo Left - 4
                new(500, GridUnitType.Pixel),
                //Lost Exo Right - 5
                new(1, GridUnitType.Star),
           ]
        };

        public ExoNotificationOptions NotificationOptions { get; set; } = ExoNotificationOptions.All;
        public int ExoValuableBodyValue { get; set; } = 20_000_000;
        public int MinBioValue { get; set; } = 0;
        public bool FilterUnconfirmed { get; set; } = true;
        /// <summary>Leaves the first logged bonus out of the values until a sample shows whether it will be paid</summary>
        public bool ShowBaseValues { get; set; }
        public DateTime IgnoredExoDate { get; set; } = DateTime.MinValue;
        public CodexEntryHistory CodexEntryHistory { get; set; } = CodexEntryHistory.Regional;
    }
}