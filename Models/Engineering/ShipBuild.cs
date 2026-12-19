using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODMVVM.Helpers.Engineering;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>The engineering in a build exported from EDSY or Coriolis.</summary>
    /// <param name="Ship">Journal name of the type of ship.</param>
    /// <param name="Skipped">Engineered modules with nothing to make, such as ones bought ready made.</param>
    public sealed record ShipBuild(string Ship, string Name, string Ident, IReadOnlyList<EngineeringWishlistItem> Items, IReadOnlyList<string> Skipped)
    {
        private const string HowTo = "Copy a build's SLEF export from EDSY or Coriolis, then try again.";

        /// <summary>Reads a SLEF export, or a Loadout from the journal, which SLEF is based on.</summary>
        /// <param name="error">What to tell the user, or null if it worked.</param>
        public static ShipBuild? Read(string? text, out string? error)
        {
            text = text?.Trim();
            error = HowTo;

            if (string.IsNullOrEmpty(text))
                return null;

            if (text.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                error = $"That is a link to a build. {HowTo}";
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
                error = "That is the JSON export from Coriolis. Choose SLEF in its export box, copy that, then try again.";
                return null;
            }

            if (build["data"] is JObject data)
                build = data;

            var ship = GetText(build["Ship"]);

            if (ship.Length == 0 || build["Modules"] is not JArray modules)
                return null;

            error = null;
            var (items, skipped) = ReadModules(modules.OfType<JObject>());
            return new(ship, GetText(build["ShipName"]), GetText(build["ShipIdent"]), items, skipped);
        }

        private static (List<EngineeringWishlistItem> Items, List<string> Skipped) ReadModules(IEnumerable<JObject> modules)
        {
            var items = new List<EngineeringWishlistItem>();
            var skipped = new List<string>();

            foreach (var json in modules)
            {
                if (json["Engineering"] is not JObject engineering)
                    continue;

                var name = GetText(engineering["BlueprintName"]);

                if (name.Length == 0)
                    continue;

                var item = GetText(json["Item"]).ToLowerInvariant();
                var module = EngineeringModuleHelper.GetModule(item);
                var blueprint = EngineeringRecipes.GetBlueprint(GetJournalName(name, module, item));

                if (blueprint == null || !blueprint.AppliesTo(module))
                {
                    skipped.Add(module == EngineeringModule.Unknown ? item : EngineeringModuleHelper.GetName(module));
                    continue;
                }

                var wanted = new EngineeringWishlistItem
                {
                    Module = module,
                    Item = item,
                    Blueprint = blueprint.FDEVName,
                    Grade = Math.Clamp(GetGrade(engineering["Level"]), blueprint.Grades[0].Grade, blueprint.MaxGrade),
                    Effect = GetEffect(GetText(engineering["ExperimentalEffect"]), module),
                };

                //The same thing on several modules is one row
                if (items.Find(x => x.Item == wanted.Item && x.Blueprint == wanted.Blueprint && x.Grade == wanted.Grade && x.Effect == wanted.Effect) is { } same)
                    same.Count++;
                else
                    items.Add(wanted);
            }

            return (items, skipped);
        }

        //EDSY has its own names for some of the merc coin blueprints
        private static string GetJournalName(string name, EngineeringModule module, string item) => name switch
        {
            "Weapon_PlasmaConversion" => $"{module}_ThermalPlasmaConversion",
            "CargoRack_Extended" => item.Contains("_size6_", StringComparison.Ordinal) ? "CargoRackS6C1_Extended" : "CargoRackS5C1_Extended",
            "FuelScoop_ScoopRateEnhanced" => "FuelScoop_Efficiency",
            "MRP_HeavyDuty" => "ModuleReinforcement_HeavyDuty",
            _ => name
        };

        private static string? GetEffect(string name, EngineeringModule module) =>
            EngineeringRecipes.GetEffect(name) is { } effect && effect.AppliesTo(module) ? effect.FDEVName : null;

        private static string GetText(JToken? token) => token is JValue { Value: string text } ? text.Trim() : string.Empty;

        private static int GetGrade(JToken? token) => token is JValue { Value: long grade } ? (int)Math.Clamp(grade, 0, 5) : 0;
    }
}
