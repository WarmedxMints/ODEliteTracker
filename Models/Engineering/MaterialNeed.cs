namespace ODEliteTracker.Models.Engineering
{
    /// <summary>How many of a material one wishlist still needs.</summary>
    public sealed record MaterialNeed(string Wishlist, int Count)
    {
        /// <summary>Puts what each wishlist needs together by material.</summary>
        public static IReadOnlyDictionary<string, IReadOnlyList<MaterialNeed>> Combine(IEnumerable<(string Wishlist, IReadOnlyDictionary<string, int> Needed)> wishlists) =>
            wishlists.SelectMany(x => x.Needed, (x, needed) => (needed.Key, Need: new MaterialNeed(x.Wishlist, needed.Value)))
                     .Where(x => x.Need.Count > 0)
                     .GroupBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
                     .ToDictionary(x => x.Key, x => (IReadOnlyList<MaterialNeed>)[.. x.Select(y => y.Need)], StringComparer.OrdinalIgnoreCase);
    }
}
