using ODEliteTracker.Services;

namespace ODEliteTracker.Extensions
{
    public static class BoxelProgressExtensions
    {
        public static bool IsContainedWithin(this BoxelProgress neighbour, BoxelProgress container, double epsilon = 0.01)
        {
            return neighbour.MinCorner.X >= container.MinCorner.X - epsilon
                && neighbour.MaxCorner.X <= container.MaxCorner.X + epsilon
                && neighbour.MinCorner.Y >= container.MinCorner.Y - epsilon
                && neighbour.MaxCorner.Y <= container.MaxCorner.Y + epsilon
                && neighbour.MinCorner.Z >= container.MinCorner.Z - epsilon
                && neighbour.MaxCorner.Z <= container.MaxCorner.Z + epsilon;
        }

        public static bool IntersectsYSlice(this BoxelProgress boxel, bool useYSlice, double targetY, double thicknessLy)
        {
            if (!useYSlice)
                return true;

            return boxel.MaxCorner.Y >= targetY - thicknessLy
                && boxel.MinCorner.Y <= targetY + thicknessLy;
        }

        public static bool IsStarInYSlice(this BoxelStar star, bool useYSlice, double targetY, double thicknessLy, ulong? selectedStarAddress = null)
        {
            if (!useYSlice || star.IsCurrent || star.SystemAddress == selectedStarAddress)
                return true;

            return Math.Abs(star.StarPos.Y - targetY) <= thicknessLy;
        }

        public static bool ShouldRenderAsNeighbour(this BoxelProgress neighbour,
                                                   BoxelProgress activeBoxel,
                                                   IEnumerable<char> enabledMassCodes,
                                                   bool onlyShowContained,
                                                   bool ignoreHiddenFlag = false)
        {
            if (!ignoreHiddenFlag && neighbour.IsHidden)
                return false;

            if (neighbour.BoxelId == activeBoxel.BoxelId)
                return false;

            char upperMassCode = char.ToUpperInvariant(neighbour.MassCode);
            bool isMassCodeEnabled = enabledMassCodes is IReadOnlySet<char> set
                ? set.Contains(upperMassCode)
                : enabledMassCodes.Contains(upperMassCode);

            if (!isMassCodeEnabled)
                return false;

            if (onlyShowContained && !neighbour.IsContainedWithin(activeBoxel))
                return false;

            return true;
        }
    }

}