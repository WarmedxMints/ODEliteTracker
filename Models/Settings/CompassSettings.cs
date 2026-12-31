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
        /// <summary>Otherwise the angle down to the target has a minus, as on the game's own pitch marks</summary>
        ShowAngleWithArrow = 1 << 6,
        HideWhenInShip = 1 << 7,
        HideWhenNoTarget = 1 << 8,
        ClearTargetWhenLeavingBody = 1 << 9,
    }

    public sealed class CompassSettings
    {
        public CompassBools Bools { get; set; } = CompassBools.HideWhenNoLongLat;
    }
}