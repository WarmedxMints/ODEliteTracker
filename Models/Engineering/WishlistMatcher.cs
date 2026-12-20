using EliteJournalReader;
using ODMVVM.Helpers.Engineering;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>How far one of the ship's modules has got with what the wishlist wants for it.</summary>
    /// <param name="IsFitted">False if the ship has no such module left to use.</param>
    /// <param name="Grade">
    /// 0 if it has no engineering, or a different blueprint, which has to start again. Any blueprint counts if only an experimental effect is wanted.
    /// </param>
    /// <param name="HasEffect">Also true if none is wanted.</param>
    public sealed record ModuleProgress(bool IsFitted, int Grade, double Quality, bool HasEffect);

    /// <summary>Finds the best module on a ship for everything in a wishlist.</summary>
    public static class WishlistMatcher
    {
        //The game uses this in place of an engineer for modules that come ready made, such as from community goals.
        //Merc coin modules have another, as engineers can work on those
        private const ulong PreEngineeredId = 399999;

        /// <summary>
        /// One entry for each of an item's modules. Matched by the type of module and not the slot, as EDSY numbers the slots differently,
        /// and modules can be swapped between slots anyway.
        /// </summary>
        public static Dictionary<EngineeringWishlistItem, IReadOnlyList<ModuleProgress>> Match(EngineeringWishlist wishlist, IReadOnlyList<EDModule>? modules)
        {
            var pairs = new List<(EngineeringWishlistItem Item, int Number, EDModule Module, ModuleProgress Progress, double Score)>();

            //Ones being left as they are don't need a module
            foreach (var item in wishlist.Items.Where(x => x.Blueprint.Length > 0 || x.Effect != null))
            {
                foreach (var module in (modules ?? []).Where(x => IsSameModule(item, x) && CanBeUsed(item, x)))
                {
                    var progress = GetProgress(item, module);
                    //A ready made rack only stands in when there isn't an extended one being worked on
                    //and an effect alone comes after a blueprint that has been started, so that it doesn't take its module
                    var score = progress.Grade == 0 ? 0 : item.Blueprint.Length == 0 ? (progress.HasEffect ? 9 : 1) : IsReadyMadeRack(module) ? 1 : progress.Grade * 10 + progress.Quality + (progress.HasEffect ? 0.5 : 0);

                    for (var i = 0; i < item.Count; i++)
                        pairs.Add((item, i, module, progress, score));
                }
            }

            var matches = wishlist.Items.ToDictionary(x => x, x => new ModuleProgress?[x.Count]);
            var used = new HashSet<EDModule>();

            //Closest to finished first
            //A module with an effect goes to something that wants it before something that doesn't
            foreach (var (item, number, module, progress, _) in pairs.OrderByDescending(x => x.Score)
                                                                     .ThenBy(x => x.Item.Effect == null && !string.IsNullOrEmpty(x.Module.Engineering?.ExperimentalEffect)))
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

        private static bool IsReadyMadeRack(EDModule module) => module.Engineering?.BlueprintName == "CargoRack_IncreasedCapacity";

        //The oldest ready made modules are listed as an engineer's work, and only show by a stat that the blueprint never changes
        private static bool IsPreEngineered(EDModule module, EngineeredModule engineering) => IsPreEngineered(module.Item, engineering);

        /// <param name="item">The module's journal name.</param>
        internal static bool IsPreEngineered(string item, EngineeredModule engineering)
        {
            if (engineering.EngineerID == PreEngineeredId)
                return true;

            //Such as the modified guardian weapons, which have blueprints that engineers can't use on them
            if (EngineeringRecipes.GetBlueprint(engineering.BlueprintName) is { } blueprint
                && EngineeringModuleHelper.GetModule(item) is var type and not EngineeringModule.Unknown
                && !blueprint.AppliesTo(type))
                return true;

            //Engineers stop at 30
            if (engineering.BlueprintName == "Sensor_Expanded" && engineering.Modifiers?.Any(x => x.Label == "DSS_PatchRadius" && x.Value > 35) == true)
                return true;

            var extra = engineering.BlueprintName switch
            {
                "FSD_LongRange" => "BootTime",
                "Misc_LightWeight" => "MaximumRange",
                "Weapon_HighCapacity" when item.Contains("railgun", StringComparison.OrdinalIgnoreCase) => "MaximumRange",
                _ => null
            };

            return extra != null && engineering.Modifiers?.Any(x => x.Label == extra) == true;
        }

        //The blueprint on a ready made module can't be changed. Drives can be given an experimental effect, but others only have what they came with
        private static bool CanBeUsed(EngineeringWishlistItem item, EDModule module)
        {
            if (item.Blueprint.Length == 0)
                return CanTakeEffect(item, module);

            //These are only made from their own module, so a plain one is no use
            if (EngineeringRecipes.GetBlueprint(item.Blueprint) is { IsMercModule: true } && !IsReadyMadeRack(module)
                && !string.Equals(module.Engineering?.BlueprintName, item.Blueprint, StringComparison.OrdinalIgnoreCase))
                return false;

            if (module.Engineering is not { } engineering || IsReadyMadeRack(module))
                return true;

            //Merc coin modules can only be given their own upgrade. Ones that aren't in the recipes yet are left alone too
            if (!string.IsNullOrEmpty(engineering.BlueprintName) && EngineeringRecipes.GetBlueprint(engineering.BlueprintName) is null or { IsMercModule: true }
                && !string.Equals(engineering.BlueprintName, item.Blueprint, StringComparison.OrdinalIgnoreCase))
                return false;

            if (!IsPreEngineered(module, engineering))
                return true;

            return string.Equals(engineering.BlueprintName, item.Blueprint, StringComparison.OrdinalIgnoreCase)
                   && engineering.Level >= item.Grade
                   && (item.Module == EngineeringModule.FrameShiftDrive
                       || item.Effect == null
                       || string.Equals(engineering.ExperimentalEffect, item.Effect, StringComparison.OrdinalIgnoreCase));
        }

        private static bool CanTakeEffect(EngineeringWishlistItem item, EDModule module)
        {
            if (module.Engineering is not { } engineering || string.IsNullOrEmpty(engineering.BlueprintName))
                return true;

            //Merc coin modules can't have one
            if (EngineeringRecipes.GetBlueprint(engineering.BlueprintName) is null or { IsMercModule: true })
                return false;

            return !IsPreEngineered(module, engineering)
                   || item.Module == EngineeringModule.FrameShiftDrive
                   || string.Equals(engineering.ExperimentalEffect, item.Effect, StringComparison.OrdinalIgnoreCase);
        }

        private static ModuleProgress GetProgress(EngineeringWishlistItem item, EDModule module)
        {
            var engineering = module.Engineering;

            //Racks from community goals are already as good as a finished extended one
            if (item.Module == EngineeringModule.CargoRack && IsReadyMadeRack(module))
                return new(true, item.Grade, 1, true);

            if (item.Blueprint.Length == 0)
                return engineering == null || string.IsNullOrEmpty(engineering.BlueprintName) ? new(true, 0, 0, false)
                    : new(true, engineering.Level, engineering.Quality, string.Equals(engineering.ExperimentalEffect, item.Effect, StringComparison.OrdinalIgnoreCase));

            //Changing the blueprint starts again from grade 1, and loses the experimental effect
            if (engineering == null || !string.Equals(engineering.BlueprintName, item.Blueprint, StringComparison.OrdinalIgnoreCase))
                return new(true, 0, 0, item.Effect == null);

            var hasEffect = item.Effect == null || string.Equals(engineering.ExperimentalEffect, item.Effect, StringComparison.OrdinalIgnoreCase);

            //A higher grade than asked for is finished. Anti-guardian protection is done in one go, and the game always lists it without any quality
            return engineering.Level > item.Grade || item.Blueprint == "GuardianModule_Sturdy" ? new(true, item.Grade, 1, hasEffect) : new(true, engineering.Level, engineering.Quality, hasEffect);
        }
    }
}
