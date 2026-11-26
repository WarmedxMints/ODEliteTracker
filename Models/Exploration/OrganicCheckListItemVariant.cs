using EliteJournalReader;

namespace ODEliteTracker.Models.Exploration
{
    public sealed record OrganicCheckListItemVariant(string VariantCodex, string LocalName, GalacticRegions Region, OrganicScanState state)
    {
        public OrganicScanState State { get; set; } = state;
    }
}
