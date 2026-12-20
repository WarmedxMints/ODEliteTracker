using ODMVVM.Helpers.Engineering;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>A material that a foot wishlist needs.</summary>
    /// <param name="Uses">How many each item needs.</param>
    public sealed record FootWishlistMaterial(FootMaterial Material, int Needed, int InLocker, int OnCarrier, IReadOnlyList<(FootWishlistItem Item, int Count)> Uses);

    /// <summary>Adds up what a foot wishlist costs.</summary>
    public static class FootRequirements
    {
        public static IReadOnlyDictionary<string, int> GetCost(FootProgress progress)
        {
            var total = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            if (FootEngineering.GetGear(progress.Item.Gear) is not { } gear)
                return total;

            var costs = progress.Grades.Select(x => FootEngineering.GetUpgrade(gear, x)?.Materials)
                                .Concat(progress.Modifications.Select(x => FootEngineering.GetModification(gear, x)?.Materials));

            foreach (var cost in costs.SelectMany(x => x ?? []))
                total[cost.FDEVName] = total.GetValueOrDefault(cost.FDEVName) + cost.Count;

            return total;
        }

        public static IReadOnlyList<FootWishlistMaterial> Create(IEnumerable<FootProgress> progress, Func<string, int> inLocker, Func<string, int> onCarrier) =>
            [.. progress.SelectMany(x => GetCost(x), (x, cost) => (x.Item, cost.Key, cost.Value))
                        .GroupBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
                        .Select(x => (Material: FootEngineering.GetMaterial(x.Key), Uses: x))
                        .Where(x => x.Material != null)
                        .Select(x => new FootWishlistMaterial(x.Material!, x.Uses.Sum(y => y.Value), inLocker(x.Uses.Key), onCarrier(x.Uses.Key),
                                                              [.. x.Uses.Select(y => (y.Item, y.Value))]))];
    }
}
