using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Ship;
using ODMVVM.Helpers.Engineering;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>What an item still needs from an engineer.</summary>
    /// <param name="Count">Modules that aren't finished.</param>
    /// <param name="NeedsGrades">False if only the experimental effect is left.</param>
    public sealed record WishlistWork(EngineeringWishlistItem Item, int Count, bool NeedsGrades, bool NeedsEffect);

    /// <summary>Which engineers to visit for what is left on a wishlist, and in what order.</summary>
    public static class WishlistRoute
    {
        //For when the ship's drive isn't known, so that the stops still come out in a sensible order
        private const double UnknownJumpRange = 30;

        private static readonly double[] increasedRange = [1.15, 1.25, 1.35, 1.45, 1.55];
        private const double MassManager = 1.04;

        /// <param name="progress">What the chosen ship already has, from <see cref="WishlistMatcher"/>.</param>
        /// <param name="ship">The ship making the trip.</param>
        /// <param name="isWishlistShip">Whether the wishlist is for that ship, so its drive will get better on the way.</param>
        public static EngineerRoute<WishlistWork> Plan(IReadOnlyDictionary<EngineeringWishlistItem, IReadOnlyList<ModuleProgress>> progress,
                                                       Func<string, EngineerStanding?> getStanding, Position start, ShipInfo? ship, bool isWishlistShip)
        {
            var work = progress.Select(x => GetWork(x.Key, x.Value)).OfType<WishlistWork>().ToList();
            var engineers = work.ToDictionary(x => x, x => GetEngineers(x, getStanding));
            var range = ship?.JumpRangeFullTank is > 0 and var known ? known : UnknownJumpRange;

            (Func<WishlistWork, bool>, double)? upgrade = null;

            if (isWishlistShip && ship != null && work.Find(x => x.Item.Blueprint == "FSD_LongRange" && x.Item.Count == 1 && progress[x.Item][0].IsFitted) is { } drive)
            {
                var multiplier = increasedRange[Math.Clamp(drive.Item.Grade, 1, increasedRange.Length) - 1] * (drive.Item.Effect == "special_fsd_heavy" ? MassManager : 1);
                var upgraded = ship.GetJumpRangeFullTank(multiplier);

                if (upgraded > range)
                    upgrade = (x => x == drive, upgraded);
            }

            return EngineerRoutePlanner.Plan(work, (x, engineer) => engineers[x].Contains(engineer), engineers.Values.SelectMany(x => x).Distinct(),
                                             (start.X, start.Y, start.Z), range, upgrade);
        }

        private static WishlistWork? GetWork(EngineeringWishlistItem item, IReadOnlyList<ModuleProgress> modules)
        {
            var grades = modules.Select(x => IsLeft(item, x with { HasEffect = true })).ToList();
            var count = modules.Where((x, i) => grades[i] || !x.HasEffect).Count();

            return count == 0 ? null : new(item, count, grades.Contains(true), modules.Any(x => !x.HasEffect));
        }

        private static bool IsLeft(EngineeringWishlistItem item, ModuleProgress module) =>
            WishlistRequirements.GetCost(item, [module], EngineeringRecipes.MaxEngineerRank) is not { MercCoins: 0, Materials.Count: 0 };

        /// <summary>
        /// Every engineer who can do it for the materials that the wishlist asks for, which are worked out from the best rank.
        /// </summary>
        private static HashSet<Engineer> GetEngineers(WishlistWork work, Func<string, EngineerStanding?> getStanding)
        {
            var (module, grade) = (work.Item.Module, work.Item.Grade);

            //Effects cost the same everywhere
            if (!work.NeedsGrades)
                return [.. EngineeringRecipes.EngineersFor(module, 1).Where(x => getStanding(x.Name) is { IsUnlocked: true })];

            return EngineerChoice.Find(module, grade, getStanding) switch
            {
                { Engineer: null } => [],
                { Rank: EngineeringRecipes.MaxEngineerRank } =>
                    [.. EngineeringRecipes.EngineersFor(module, grade).Where(x => getStanding(x.Name) is { IsUnlocked: true, Rank: EngineeringRecipes.MaxEngineerRank })],
                var best => [best.Engineer]
            };
        }
    }
}
