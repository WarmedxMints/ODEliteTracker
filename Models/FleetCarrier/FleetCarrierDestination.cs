using ODEliteTracker.Localisation;

namespace ODEliteTracker.Models.FleetCarrier
{
    public sealed class FleetCarrierDestination
    {
        private string? systemName;

        public FleetCarrierDestination()
        {
            BodyName = string.Empty;
        }

        public FleetCarrierDestination(string systemName, string bodyName, ulong systemAddress, DateTime departureTime)
        {
            SystemName = systemName;
            BodyName = bodyName;
            SystemAddress = systemAddress;
            DepartureTime = departureTime;
        }

        public string SystemName
        {
            get => systemName ?? Loc.Get("No Jump Set");
            set => systemName = value;
        }
        public string BodyName { get; set; }
        public ulong SystemAddress { get; set; }
        public DateTime DepartureTime { get; set; } = DateTime.MinValue;
        public bool Arrived => DepartureTime <= DateTime.UtcNow;

        public void Reset()
        {
            systemName = null;
            BodyName = string.Empty;
        }
    }
}