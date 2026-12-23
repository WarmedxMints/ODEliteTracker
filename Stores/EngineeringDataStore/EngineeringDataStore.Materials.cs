using EliteJournalReader;
using EliteJournalReader.Events;
using ODMVVM.Helpers;
using ODMVVM.Helpers.Engineering;
using System.Collections.Concurrent;

namespace ODEliteTracker.Stores
{
    public sealed partial class EngineeringDataStore
    {
        public int GetMaterialCount(string fdevName) => materials.GetValueOrDefault(fdevName);

        private static ConcurrentDictionary<string, int> NewMaterials() => new(StringComparer.OrdinalIgnoreCase);

        private void SetMaterials(IEnumerable<Material> all)
        {
            var updated = NewMaterials();

            foreach (var material in all)
                updated[material.Name] = material.Count;

            materials = updated;

            if (IsLive)
                MaterialsUpdated.Invoke(this, EventArgs.Empty);
        }

        private void SpendMaterials(IEnumerable<Material>? spent)
        {
            if (spent != null)
                ChangeMaterials(spent.Select(x => (x.Name, (string?)x.Category, -x.Count)));
        }

        //The same material can be listed twice in one event, so each is applied in turn
        private void ChangeMaterials(IEnumerable<(string Name, string? Category, int Change)> changes)
        {
            //Storage goes back to how it was when an operation ends, and the game then lists it again with any rewards
            if (inOperation)
                return;

            var changed = false;

            foreach (var (name, category, change) in changes)
            {
                if (string.IsNullOrEmpty(name) || change == 0 || !IsShipMaterial(name, category))
                    continue;

                var max = EliteShipMaterialHelper.GetMaterial(name).MaxCount ?? int.MaxValue;
                materials[name] = Math.Clamp(materials.GetValueOrDefault(name) + change, 0, max);
                changed = true;
            }

            if (changed && IsLive)
                MaterialsUpdated.Invoke(this, EventArgs.Empty);
        }

        //The same events are used for on foot items. The category lets in any ship material the game adds later
        private static bool IsShipMaterial(string name, string? category) =>
            EliteShipMaterialHelper.GetMaterial(name).Type != MaterialType.Unknown
            || category is "Raw" or "Manufactured" or "Encoded"
                or "$MICRORESOURCE_CATEGORY_Elements;" or "$MICRORESOURCE_CATEGORY_Manufactured;" or "$MICRORESOURCE_CATEGORY_Encoded;";

        //The journal leaves the coins out of a craft, so they come from the recipe. Experimental effects don't cost any
        private static int GetMercCoinCost(EngineerCraftEvent.EngineerCraftEventArgs craft)
        {
            if (!string.IsNullOrEmpty(craft.ApplyExperimentalEffect))
                return 0;

            return EngineeringRecipes.GetBlueprint(craft.BlueprintName)?.Grades.FirstOrDefault(x => x.Grade == craft.Level)?.MercCoins ?? 0;
        }

        private void SpendMercCoins(int spent)
        {
            if (spent <= 0 || MercCoins == null)
                return;

            MercCoins = Math.Max(0, MercCoins.Value - spent);

            if (IsLive)
                MercCoinsUpdated.Invoke(this, EventArgs.Empty);
        }
    }
}
