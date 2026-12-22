namespace ODEliteTracker.Models.Colonisation
{
    /// <summary>
    /// One contribution of goods, kept with its time so totals can be worked out for a period
    /// </summary>
    public sealed record ConstructionDelivery(DateTime TimeUtc, string SystemName, bool ToCarrier, ulong Amount);

    /// <summary>
    /// Tonnage delivered to one system within a period, split by where it went
    /// </summary>
    public sealed record ConstructionDeliveryTotal(string SystemName, ulong Depots, ulong Carriers)
    {
        public ulong Total => Depots + Carriers;
    }
}
