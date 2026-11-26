namespace ODEliteTracker.Models.Settings
{
    public sealed class NotableBodyNotificationOptions
    {
        public BodyNotification BodyNotifications { get; set; } = BodyNotification.All & ~ BodyNotification.MiningSignals;
        public int DiverseLifeLimit { get; set; } = 9;
        public double HighSurfaceGravity { get; set; } = 29;
        public double LargeRadius { get; set; } = 18_000;
        public double SmallRadius { get; set; } = 300;
        public double LargeRadiusRocky { get; set; } = 2000;
        public double EccentricityMin { get; set; } = 0.9;
        public double FastRotationMin { get; set; } = 8;
        public double FastOrbit { get; set; } = 8;
        public double RingWidthRadiusMultiplier { get; set; } = 5;
    }
}
