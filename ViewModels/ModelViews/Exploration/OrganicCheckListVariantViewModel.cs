using ODEliteTracker.Models;
using ODEliteTracker.Models.Exploration;
using ODMVVM.Helpers;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.Exploration
{
    public sealed class OrganicCheckListVariantViewModel(OrganicCheckListItemVariant? variant) : ODObservableObject
    {
        public string CodexValue => variant?.VariantCodex ?? string.Empty;
        public string LocalName => variant?.LocalName ?? string.Empty;
        public string Region => variant?.Region.GetEnumDescription() ?? string.Empty;
        public string ScanStage => variant?.State.GetEnumDescription() ?? string.Empty;
        public OrganicScanState StageValue => variant?.State ?? OrganicScanState.Unavailable;
    }
}
