namespace ODEliteTracker.ViewModels.ModelViews.Colonisation
{
    /// <summary>
    /// Tonnage delivered over one period, split into depots and carriers
    /// </summary>
    public sealed class ConstructionDeliveredVM(ulong depots, ulong carriers)
    {
        public string Depots { get; } = $"{depots:N0} t";
        public string Carriers { get; } = $"{carriers:N0} t";
        public string Total { get; } = $"{depots + carriers:N0} t";
    }
}
