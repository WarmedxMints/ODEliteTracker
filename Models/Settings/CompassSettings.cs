namespace ODEliteTracker.Models.Settings
{
    [Flags]
    public enum CompassBools
    {
        None = 0,
        HideWhenInSRV = 1 << 1,
        HideWhenOnFoot = 1 << 2,
        HideWhenNoLongLat = 1 << 3,
        // 1 << 4 was hide the target. It was never saved, so without it doesn't mean it was turned off
        ShowTargetWhenNotActive = 1 << 5,
    }

    public sealed class CompassSettings
    {
        public CompassBools Bools { get; set; } = CompassBools.HideWhenNoLongLat;
    }
}