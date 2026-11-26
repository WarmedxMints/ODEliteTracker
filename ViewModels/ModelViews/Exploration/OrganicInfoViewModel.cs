using ODExobiology;

namespace ODEliteTracker.ViewModels.ModelViews.Exploration
{
    public sealed class OrganicInfoViewModel(OrganicInfo organicInfo)
    {
        public string EnglishName => organicInfo.EnglishName;
        public int Value { get; } = organicInfo.Value;
        public int ColonyRange { get; } = organicInfo.ColonyRange;
    }
}
