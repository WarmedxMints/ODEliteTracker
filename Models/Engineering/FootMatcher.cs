using ODMVVM.Helpers.Engineering;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>What is left to do for an item on a foot wishlist.</summary>
    /// <param name="Owned">The suit or weapon to work on, or null to start with a new one.</param>
    /// <param name="NoRoom">There is one, but the modifications it already has don't leave enough slots.</param>
    public sealed record FootProgress(FootWishlistItem Item, OwnedFootGear? Owned, bool NoRoom)
    {
        /// <summary>The grades still to buy. New ones are counted from grade 1.</summary>
        public IEnumerable<int> Grades => Enumerable.Range(1, Item.Grade).Where(x => x > (Owned?.Grade ?? 1));
        public IReadOnlyList<string> Modifications { get; } = [.. FootMatcher.GetMissing(Item, Owned)];
        public bool IsDone => Owned != null && Modifications.Count == 0 && !Grades.Any();
    }

    /// <summary>Finds which of the commander's suits and weapons each item is for.</summary>
    public static class FootMatcher
    {
        /// <param name="owned">What to choose from, or null if the list isn't being compared.</param>
        public static IReadOnlyDictionary<FootWishlistItem, FootProgress> Match(FootWishlist list, IEnumerable<OwnedFootGear>? owned)
        {
            var left = owned?.ToList() ?? [];
            var matches = new Dictionary<FootWishlistItem, FootProgress>();

            //Items that want the most go first, so that a plain one doesn't take what they need
            foreach (var item in list.Items.OrderByDescending(x => x.Modifications.Count).ThenByDescending(x => x.Grade))
            {
                var same = left.Where(x => string.Equals(x.Gear, item.Gear, StringComparison.OrdinalIgnoreCase)).ToList();
                var best = same.Where(x => HasRoom(item, x))
                               .OrderBy(x => GetMissing(item, x).Count())
                               .ThenByDescending(x => Math.Min(x.Grade, item.Grade))
                               .ThenBy(x => x.Modifications.Count)
                               .FirstOrDefault();

                if (best != null)
                    left.Remove(best);

                matches[item] = new(item, best, best == null && same.Count > 0);
            }

            return matches;
        }

        internal static IEnumerable<string> GetMissing(FootWishlistItem item, OwnedFootGear? owned) =>
            item.Modifications.Where(x => owned?.Modifications.Contains(x, StringComparer.OrdinalIgnoreCase) != true);

        //Modifications can't be taken off again
        private static bool HasRoom(FootWishlistItem item, OwnedFootGear owned) =>
            owned.Modifications.Count + GetMissing(item, owned).Count() <= FootEngineering.SlotsAt(Math.Max(item.Grade, owned.Grade));
    }
}
