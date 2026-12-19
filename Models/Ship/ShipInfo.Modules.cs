using EliteJournalReader;
using EliteJournalReader.Events;
using Newtonsoft.Json.Linq;

namespace ODEliteTracker.Models.Ship
{
    /// <summary>
    /// Keeps the ship up to date between Loadout events. The game writes one after leaving outfitting, but not after
    /// engineering, where the next can be hours away. Each Loadout still replaces everything here
    /// </summary>
    public sealed partial class ShipInfo
    {
        private static readonly string[] engineeringProperties =
        [
            "Engineer",
            "EngineerID",
            "BlueprintID",
            "BlueprintName",
            "Level",
            "Quality",
            "ExperimentalEffect",
            "ExperimentalEffect_Localised",
            "Modifiers",
        ];

        /// <summary>
        /// Applies an engineering roll or experimental effect. The event has the module's full, final engineering
        /// </summary>
        /// <returns>False if it isn't for a module on this ship</returns>
        internal bool ApplyEngineering(EngineerCraftEvent.EngineerCraftEventArgs craft)
        {
            var module = FindModule(craft.Slot);

            if (module == null || craft.OriginalEvent == null || !SameItem(module.Item, craft.Module))
                return false;

            var engineering = new JObject();
            foreach (var property in engineeringProperties)
            {
                if (craft.OriginalEvent[property] is JToken value)
                    engineering[property] = value.DeepClone();
            }

            var oldModifiers = module.Engineering?.Modifiers;
            UnladenMass = Math.Round(UnladenMass + GetChange("Mass", oldModifiers, craft.Modifiers), 6);
            CargoCapacity += (int)Math.Round(GetChange("CargoCapacity", oldModifiers, craft.Modifiers));

            EditModules(modules =>
            {
                if (FindModule(modules, craft.Slot) is JObject json)
                    json["Engineering"] = engineering;
            });
            return true;
        }

        //The events don't give a module's mass or capacity, so the ship's totals wait for the Loadout written on leaving outfitting
        internal void ModuleFitted(ModuleBuyEvent.ModuleBuyEventArgs bought)
            => EditModules(modules => Fit(modules, bought.Slot, bought.BuyItem, bought.BuyPrice));

        internal void ModuleFitted(ModuleRetrieveEvent.ModuleRetrieveEventArgs retrieved)
            => EditModules(modules => Fit(modules, retrieved.Slot, retrieved.RetrievedItem, null, retrieved.EngineerModifications, retrieved.Level, retrieved.Quality));

        internal void ModuleRemoved(ModuleSellEvent.ModuleSellEventArgs sold)
            => EditModules(modules => FindModule(modules, sold.Slot)?.Remove());

        internal void ModuleRemoved(ModuleStoreEvent.ModuleStoreEventArgs stored)
            => EditModules(modules =>
            {
                if (string.IsNullOrEmpty(stored.ReplacementItem))
                    FindModule(modules, stored.Slot)?.Remove();
                else
                    Fit(modules, stored.Slot, stored.ReplacementItem, null);
            });

        internal void ModuleRemoved(MassModuleStoreEvent.MassModuleStoreEventArgs stored)
            => EditModules(modules =>
            {
                foreach (var item in stored.Items ?? [])
                    FindModule(modules, item.Slot)?.Remove();
            });

        internal void ModulesSwapped(ModuleSwapEvent.ModuleSwapEventArgs swap)
            => EditModules(modules =>
            {
                var from = FindModule(modules, swap.FromSlot);
                var to = FindModule(modules, swap.ToSlot);

                if (from != null)
                    from["Slot"] = swap.ToSlot;
                if (to != null)
                    to["Slot"] = swap.FromSlot;
            });

        /// <summary>
        /// Edits a copy, as the interface can be reading the current one
        /// </summary>
        private void EditModules(Action<JArray> edit)
        {
            var ship = (JObject)ShipJson.DeepClone();

            if (ship["Modules"] is not JArray modules)
                return;

            edit(modules);
            ship["UnladenMass"] = UnladenMass;
            ship["CargoCapacity"] = CargoCapacity;
            SetModules(modules.ToObject<List<EDModule>>() ?? []);

            if (shipStatsInfo != null)
                ship["MaxJumpRange"] = Math.Round(GetMaxJumpRange(shipStatsInfo), 6);
            ShipJson = ship;
        }

        /// <summary>
        /// As the game works it out, no cargo and only the fuel for one full jump, even if the tank is smaller than that
        /// </summary>
        private double GetMaxJumpRange(ShipStatsInfo stats)
            => CalcJumpRange(stats, stats.MaxfuelPerJump, 0);

        private static void Fit(JArray modules, string slot, string item, long? value, string? blueprint = null, int level = 0, double quality = 0)
        {
            var module = new JObject
            {
                ["Slot"] = slot,
                ["Item"] = ToLoadoutName(item),
                ["On"] = true,
                ["Priority"] = 1,
                ["Health"] = 1.0,
            };

            if (value != null)
                module["Value"] = value;

            if (!string.IsNullOrEmpty(blueprint))
            {
                module["Engineering"] = new JObject
                {
                    ["BlueprintName"] = blueprint,
                    ["Level"] = level,
                    ["Quality"] = quality,
                };
            }

            if (FindModule(modules, slot) is JObject current)
                current.Replace(module);
            else
                modules.Add(module);
        }

        private static JObject? FindModule(JArray modules, string slot)
            => modules.OfType<JObject>().FirstOrDefault(x => string.Equals((string?)x["Slot"], slot, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// How much a stat changes between two sets of modifiers. Only changed stats are listed, with the stock value alongside
        /// </summary>
        private static double GetChange(string label, IReadOnlyList<EngineeringModifiers>? before, IReadOnlyList<EngineeringModifiers>? after)
        {
            EngineeringModifiers? oldModifier = Find(before);
            EngineeringModifiers? newModifier = Find(after);

            var oldValue = oldModifier?.Value ?? newModifier?.OriginalValue ?? 0;
            var newValue = newModifier?.Value ?? oldModifier?.OriginalValue ?? 0;
            return newValue - oldValue;

            EngineeringModifiers? Find(IReadOnlyList<EngineeringModifiers>? modifiers)
            {
                foreach (var modifier in modifiers ?? [])
                {
                    if (modifier.Label == label)
                        return modifier;
                }
                return null;
            }
        }

        private static bool SameItem(string first, string second)
            => string.Equals(ToLoadoutName(first), ToLoadoutName(second), StringComparison.Ordinal);

        /// <summary>
        /// Outfitting events use $int_cargorack_size5_class1_name; where Loadout has int_cargorack_size5_class1
        /// </summary>
        private static string ToLoadoutName(string item)
        {
            item = item.ToLowerInvariant();
            return item.StartsWith('$') && item.EndsWith("_name;") ? item[1..^6] : item;
        }
    }
}
