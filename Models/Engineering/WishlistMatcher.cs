using EliteJournalReader;
using ODMVVM.Helpers.Engineering;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>How far one of the ship's modules has got with what the wishlist wants for it.</summary>
    /// <param name="IsFitted">False if the ship has no such module left to use.</param>
    /// <param name="Grade">0 if it has no engineering, or a different blueprint, which has to start again.</param>
    /// <param name="HasEffect">Also true if none is wanted.</param>
    public sealed record ModuleProgress(bool IsFitted, int Grade, double Quality, bool HasEffect);

    /// <summary>Finds the best module on a ship for everything in a wishlist.</summary>
    public static class WishlistMatcher
    {
        /// <summary>
        /// One entry for each of an item's modules. Matched by the type of module and not the slot, as EDSY numbers the slots differently,
        /// and modules can be swapped between slots anyway.
        /// </summary>
        public static Dictionary<EngineeringWishlistItem, IReadOnlyList<ModuleProgress>> Match(EngineeringWishlist wishlist, IReadOnlyList<EDModule>? modules)
        {
            var pairs = new List<(EngineeringWishlistItem Item, int Number, EDModule Module, ModuleProgress Progress, double Score)>();

            foreach (var item in wishlist.Items)
            {
                foreach (var module in (modules ?? []).Where(x => IsSameModule(item, x)))
                {
                    var progress = GetProgress(item, module);
                    var score = progress.Grade == 0 ? 0 : progress.Grade * 10 + progress.Quality + (progress.HasEffect ? 0.5 : 0);

                    for (var i = 0; i < item.Count; i++)
                        pairs.Add((item, i, module, progress, score));
                }
            }

            var matches = wishlist.Items.ToDictionary(x => x, x => new ModuleProgress?[x.Count]);
            var used = new HashSet<EDModule>();

            //Closest to finished first
            foreach (var (item, number, module, progress, _) in pairs.OrderByDescending(x => x.Score))
            {
                if (matches[item][number] == null && used.Add(module))
                    matches[item][number] = progress;
            }

            return matches.ToDictionary(x => x.Key, x => (IReadOnlyList<ModuleProgress>)[.. x.Value.Select(y => y ?? new(false, 0, 0, x.Key.Effect == null))]);
        }

        //Ones added by hand can be any size
        private static bool IsSameModule(EngineeringWishlistItem item, EDModule module) => item.Item != null
            ? string.Equals(item.Item, module.Item, StringComparison.OrdinalIgnoreCase)
            : EngineeringModuleHelper.GetModule(module.Item) == item.Module && IsRightSize(item.Blueprint, module.Item);

        //The sizes of extended rack have their own blueprints
        private static bool IsRightSize(string blueprint, string module) => blueprint switch
        {
            "CargoRackS5C1_Extended" => module.Contains("_size5_", StringComparison.OrdinalIgnoreCase),
            "CargoRackS6C1_Extended" => module.Contains("_size6_", StringComparison.OrdinalIgnoreCase),
            _ => true
        };

        private static ModuleProgress GetProgress(EngineeringWishlistItem item, EDModule module)
        {
            var engineering = module.Engineering;

            //Racks from community goals are already as good as a finished extended one
            if (item.Module == EngineeringModule.CargoRack && engineering?.BlueprintName == "CargoRack_IncreasedCapacity")
                return new(true, item.Grade, 1, true);

            //Changing the blueprint starts again from grade 1, and loses the experimental effect
            if (engineering == null || !string.Equals(engineering.BlueprintName, item.Blueprint, StringComparison.OrdinalIgnoreCase))
                return new(true, 0, 0, item.Effect == null);

            var hasEffect = item.Effect == null || string.Equals(engineering.ExperimentalEffect, item.Effect, StringComparison.OrdinalIgnoreCase);

            //A higher grade than asked for is finished
            return engineering.Level > item.Grade ? new(true, item.Grade, 1, hasEffect) : new(true, engineering.Level, engineering.Quality, hasEffect);
        }
    }
}
