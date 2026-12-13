using ODEliteTracker.Models.Galaxy;
using ODMVVM.ViewModels;

namespace ODEliteTracker.Services
{
    public sealed record BoxelStar(
        ulong SystemAddress,
        string Name,
        int SystemIndex,
        Position StarPos,
        bool IsCurrent = false,
        bool IsFromNavRoute = false);

    public sealed class BoxelProgress : ODObservableObject
    {
        public ulong BoxelId { get; init; }
        public string DisplayName { get; set; } = string.Empty;
        public char MassCode { get; init; }
        public double SideLengthLy { get; init; }
        public double FootprintAreaSqLy => SideLengthLy * SideLengthLy;
        public double VolumeCubicLy => SideLengthLy * SideLengthLy * SideLengthLy;
        private bool isHidden;
        public bool IsHidden
        {
            get => isHidden;
            set
            {
                if (SetProperty(ref isHidden, value))
                    OnPropertyChanged(nameof(IsHidden));
            }
        }
        private bool isSelected;
        public bool IsSelected
        {
            get => isSelected;
            set
            {
                isSelected = value;
                OnPropertyChanged(nameof(IsSelected));
            }
        }
        public required Position MinCorner { get; init; }
        public required Position MaxCorner { get; init; }
        public Position Center => new((MinCorner.X + MaxCorner.X) * 0.5,
                                      (MinCorner.Y + MaxCorner.Y) * 0.5,
                                      (MinCorner.Z + MaxCorner.Z) * 0.5);

        public Dictionary<ulong, BoxelStar> VisitedStars { get; } = [];
        public Dictionary<ulong, BoxelStar> KnownUnvisitedStars { get; } = [];
        public int HighestSystemIndexSeen { get; set; } = -1;

        public int EstimatedTotalSystems => HighestSystemIndexSeen >= 0 ? HighestSystemIndexSeen + 1 : VisitedStars.Count;
        public double CompletionRatio => EstimatedTotalSystems > 0 ? (double)VisitedStars.Count / EstimatedTotalSystems : 0;
        public string CompletionRaioString => $"{CompletionRatio:P0}";

        public (bool contains, BoxelStar? star) Contains(ulong address)
        {
            if (VisitedStars.TryGetValue(address, out var visited))
                return (true, visited);

            if (KnownUnvisitedStars.TryGetValue(address, out var unvisited))
                return (true, unvisited);

            return (false, null);
        }
    }
}