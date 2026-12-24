using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Ship;
using ODMVVM.Helpers.Engineering;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>The engineering in a build that was shared, or exported from EDSY or Coriolis.</summary>
    /// <param name="Ship">Journal name of the type of ship.</param>
    /// <param name="Skipped">Engineered modules with nothing to make, such as ones bought ready made, or that we have no recipe for.</param>
    public sealed record ShipBuild(string Ship, string Name, string Ident, IReadOnlyList<EngineeringWishlistItem> Items, IReadOnlyList<string> Skipped)
    {
        private static string HowTo => Loc.Get("Copy a share code or link, or a build's SLEF export from EDSY or Coriolis, then try again.");

        /// <summary>Reads a share code, a link from a website, a SLEF export, or a Loadout from the journal, which they are all based on.</summary>
        /// <param name="error">What to tell the user, or null if it worked.</param>
        /// <param name="includeUnmodified">Also lists modules that could be engineered.</param>
        public static ShipBuild? Read(string? text, out string? error, bool includeUnmodified = false)
        {
            if (Parse(text, out error) is not { } build)
                return null;

            var (items, skipped) = ReadModules(((JArray)build["Modules"]!).OfType<JObject>(), includeUnmodified, true);
            return new(GetText(build["Ship"]), GetText(build["ShipName"]), GetText(build["ShipIdent"]), items, skipped);
        }

        /// <summary>The build's Loadout, which always has a ship and a list of modules.</summary>
        internal static JObject? Parse(string? text, out string? error)
        {
            text = text?.Trim();
            error = HowTo;

            if (string.IsNullOrEmpty(text))
                return null;

            text = BuildLink.FromPage(text) ?? text;

            if (ShareCode.Unpack(text, out var codeError) is { } shared)
                text = shared;
            else if (codeError != null)
            {
                error = codeError;
                return null;
            }

            if (BuildLink.IsLink(text))
            {
                if (BuildLink.Unpack(text, out error) is not { } linked)
                    return null;

                text = linked;
                error = Loc.Get("There is no build in that link.");
            }

            if (text.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                error = Loc.Get("That link can't be imported. Copy a share code or a link from Elite Tracker, or a build's SLEF export from EDSY or Coriolis, then try again.");
                return null;
            }

            JToken json;

            try
            {
                json = JToken.Parse(text);
            }
            catch (JsonException)
            {
                return null;
            }

            //Only the first build is used if there are several
            if (json is JArray { Count: > 0 } all)
                json = all[0];

            if (json is not JObject build)
                return null;

            if (GetText(build["$schema"]).Contains("coriolis", StringComparison.OrdinalIgnoreCase))
            {
                error = Loc.Get("That is the JSON export from Coriolis. Choose SLEF in its export box, copy that, then try again.");
                return null;
            }

            if (build["data"] is JObject data)
                build = data;

            if (GetText(build["Ship"]).Length == 0 || build["Modules"] is not JArray)
                return null;

            error = null;
            return build;
        }

        /// <summary>What one of the commander's own ships has now. Each module is listed separately, so that any of them can be changed.</summary>
        /// <param name="includeUnmodified">Also lists modules that could be engineered.</param>
        public static ShipBuild Read(ShipInfo ship, bool includeUnmodified)
        {
            var (items, skipped) = ReadModules((ship.ShipJson["Modules"] as JArray ?? []).OfType<JObject>(), includeUnmodified, false);
            return new(ship.ShipTypeFDEVName, ship.Name, ship.Ident, [.. items.OrderBy(x => EngineeringModuleHelper.GetCategory(x.Module))], skipped);
        }

        private static EngineeringWishlistItem? ReadUnmodified(string item)
        {
            var module = EngineeringModuleHelper.GetModule(item);

            //Merc coin upgrades need their own module, so there is nothing to choose for a plain cargo rack
            return EngineeringModuleHelper.IsInGame(module) && EngineeringRecipes.BlueprintsFor(module).Any(x => !x.IsMercModule) ? new() { Module = module, Item = item } : null;
        }

        /// <param name="merge">Puts the same thing on several modules in one row.</param>
        private static (List<EngineeringWishlistItem> Items, List<string> Skipped) ReadModules(IEnumerable<JObject> modules, bool includeUnmodified, bool merge)
        {
            var items = new List<EngineeringWishlistItem>();
            var skipped = new List<string>();

            foreach (var json in modules)
            {
                if (json["Engineering"] is not JObject engineering)
                {
                    if (includeUnmodified && ReadUnmodified(GetText(json["Item"]).ToLowerInvariant()) is { } unmodified)
                        Add(unmodified);

                    continue;
                }

                var item = GetText(json["Item"]).ToLowerInvariant();

                if (item.Length == 0 && GetText(engineering["BlueprintName"]).Length == 0)
                    continue;

                var module = EngineeringModuleHelper.GetModule(item);

                if (ReadEngineering(item, engineering) is { } known && EngineeringModuleHelper.IsInGame(module))
                    Add(new() { Module = module, Item = item, Blueprint = known.Blueprint, Grade = known.Grade, Effect = known.Effect });
                else
                    skipped.Add(module == EngineeringModule.Unknown ? item : EngineeringModuleHelper.GetName(module));
            }

            return (items, skipped);

            void Add(EngineeringWishlistItem wanted)
            {
                if (merge && items.Find(x => x.Item == wanted.Item && x.Blueprint == wanted.Blueprint && x.Grade == wanted.Grade && x.Effect == wanted.Effect) is { } same)
                    same.Count++;
                else
                    items.Add(wanted);
            }
        }

        /// <param name="item">Journal name, in lower case.</param>
        /// <returns>Null if we have no recipe for it.</returns>
        internal static ModuleEngineering? ReadEngineering(string item, JObject engineering)
        {
            //EDSY leaves the name empty for some merc coin modules
            var name = GetText(engineering["BlueprintName"]);

            if (name.Length == 0 && item == "hpt_basicmissilerack_fixed_large" && GetText(engineering["ExperimentalEffect"]) == "special_drag_munitions")
                name = "SeekerMissileRackLarge_ExposingMissiles";

            var module = EngineeringModuleHelper.GetModule(item);
            var blueprint = EngineeringRecipes.GetBlueprint(GetJournalName(name, module, item));

            if (blueprint == null || !blueprint.AppliesTo(module))
                return null;

            //Merc modules come at grade 1, even when there is nothing to roll until grade 2
            var lowest = blueprint.IsMercModule ? 1 : blueprint.Grades[0].Grade;
            return new(blueprint.FDEVName, Math.Clamp(GetGrade(engineering["Level"]), lowest, blueprint.MaxGrade),
                       blueprint.IsMercModule ? null : GetEffect(GetText(engineering["ExperimentalEffect"]), module));
        }

        //EDSY and Coriolis have their own names for some of the merc coin blueprints
        private static string GetJournalName(string name, EngineeringModule module, string item) => name switch
        {
            "Weapon_PlasmaConversion" => $"{module}_ThermalPlasmaConversion",
            "CargoRack_Extended" => item.Contains("_size6_", StringComparison.Ordinal) ? "CargoRackS6C1_Extended" : "CargoRackS5C1_Extended",
            "FuelScoop_ScoopRateEnhanced" => "FuelScoop_Efficiency",
            "MRP_HeavyDuty" => "ModuleReinforcement_HeavyDuty",
            "Weapon_HighYieldEnzyme" => "EnzymeMissileRack_HighYield",
            "Weapon_LongRangeMiningLaser" => "MiningLaser_LongRange",
            "Weapon_DoubleScreaming" => item.Contains("_large", StringComparison.Ordinal) ? "FragmentCannonLarge_DoubleScreaming" : "FragmentCannonSmall_DoubleScreaming",
            "Weapon_RapidPhase" => "MultiCannon_Rapid",
            "Weapon_EnduringFeedback" => "RailGun_LongShot",
            "Weapon_DragSeeker" => "SeekerMissileRack_Drag",
            "Weapon_LightweightThermalSeeker" => "SeekerMissileRack_LightweightThermal",
            "Weapon_LockdownSeeker" => item.Contains("_large", StringComparison.Ordinal) ? "SeekerMissileRackLarge_Lockdown" : "SeekerMissileRackMedium_Lockdown",
            "Weapon_FarReaching" => "AbrasionBlaster_FarReaching",
            "Weapon_Regenerative" => "BurstLaser_Regenerative",
            "Weapon_OverloadedBeam" => "BeamLaser_Overloaded",
            "Weapon_ForceImpact" => "Cannon_ForceImpact",
            "Weapon_ExposingSeeker" => "SeekerMissileRackLarge_ExposingMissiles",
            "Sensor_LongRangeDSS" => "DetailedSurfaceScanner_LongRange",
            //Such as int_powerdistributor_size6_class5, which is PowerDistributorS6C5_SupportFocused
            "PowerDistributor_SupportFocused" => item.Replace("int_powerdistributor_size", "PowerDistributorS").Replace("_class", "C") + "_SupportFocused",
            _ => name
        };

        /// <summary>The other way round, for opening a build on one of them.</summary>
        internal static string GetSiteName(string name, ShipyardWebSite site) => name switch
        {
            "FuelScoop_Efficiency" => "FuelScoop_ScoopRateEnhanced",
            "ModuleReinforcement_HeavyDuty" => "MRP_HeavyDuty",
            "EnzymeMissileRack_HighYield" => "Weapon_HighYieldEnzyme",
            "MiningLaser_LongRange" => "Weapon_LongRangeMiningLaser",
            "MultiCannon_Rapid" => "Weapon_RapidPhase",
            "RailGun_LongShot" => "Weapon_EnduringFeedback",
            "SeekerMissileRack_Drag" => "Weapon_DragSeeker",
            "SeekerMissileRack_LightweightThermal" => "Weapon_LightweightThermalSeeker",
            "AbrasionBlaster_FarReaching" => "Weapon_FarReaching",
            "DetailedSurfaceScanner_LongRange" => "Sensor_LongRangeDSS",
            //EDSY has the journal's names for these
            "BurstLaser_Regenerative" when site == ShipyardWebSite.Coriolis => "Weapon_Regenerative",
            "BeamLaser_Overloaded" when site == ShipyardWebSite.Coriolis => "Weapon_OverloadedBeam",
            "Cannon_ForceImpact" when site == ShipyardWebSite.Coriolis => "Weapon_ForceImpact",
            "SeekerMissileRackLarge_ExposingMissiles" when site == ShipyardWebSite.Coriolis => "Weapon_ExposingSeeker",
            _ when name.EndsWith("_ThermalPlasmaConversion", StringComparison.Ordinal) => "Weapon_PlasmaConversion",
            _ when name.EndsWith("_DoubleScreaming", StringComparison.Ordinal) => "Weapon_DoubleScreaming",
            _ when name.EndsWith("_Lockdown", StringComparison.Ordinal) => "Weapon_LockdownSeeker",
            _ when name.StartsWith("CargoRack", StringComparison.Ordinal) && name.EndsWith("_Extended", StringComparison.Ordinal) => "CargoRack_Extended",
            _ when name.EndsWith("_SupportFocused", StringComparison.Ordinal) => "PowerDistributor_SupportFocused",
            _ => name
        };

        private static string? GetEffect(string name, EngineeringModule module) =>
            EngineeringRecipes.GetEffect(name) is { } effect && effect.AppliesTo(module) ? effect.FDEVName : null;

        internal static string GetText(JToken? token) => token is JValue { Value: string text } ? text.Trim() : string.Empty;

        private static int GetGrade(JToken? token) => token is JValue { Value: long grade } ? (int)Math.Clamp(grade, 0, 5) : 0;
    }
}
