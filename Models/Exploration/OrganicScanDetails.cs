using EliteJournalReader;

namespace ODEliteTracker.Models.Exploration
{
    public sealed class OrganicScanDetails(OrganicScanStage stage, double longitude, double latitude)
    {
        public OrganicScanStage ScanStage { get; set; } = stage;
        public double Longitude { get; set; } = longitude;
        public double Latitude { get; set; } = latitude;
        public double Distance { get; set; }
        public ScanNotificationState DistanceState { get; set; }
        public bool HasPos => Math.Abs(Longitude) > 0.001 || Math.Abs(Latitude) > 0.001;
    }
}
