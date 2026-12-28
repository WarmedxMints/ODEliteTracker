using ODEliteTracker.ViewModels.ModelViews.Shared;

namespace ODEliteTracker.Models.Settings
{
    public sealed class BGSViewSettings
    {
        public bool HideSystemsWithoutData { get; set; } = true;
        public int SelectedTab { get; set; }
        public string TopMostBountyFaction { get; set; } = string.Empty;
        public BountySorting Sorting { get; set; }
        /// <summary>How much of the influence chart to show, or 0 for all of it</summary>
        public int InfluenceDays { get; set; } = 90;
    }
}