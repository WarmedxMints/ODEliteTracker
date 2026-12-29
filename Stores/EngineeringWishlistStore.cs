using Newtonsoft.Json;
using ODEliteTracker.Database;
using ODEliteTracker.Models.Engineering;
using ODEliteTracker.Services;
using ODJournalDatabase.Database.DTOs;
using ODJournalDatabase.Database.Interfaces;
using ODMVVM.Helpers.Engineering;

namespace ODEliteTracker.Stores
{
    /// <summary>Loads and saves each commander's engineering wishlists.</summary>
    public sealed class EngineeringWishlistStore(IODDatabaseProvider databaseProvider, AppLogService appLog)
    {
        private readonly ODEliteTrackerDatabaseProvider databaseProvider = (ODEliteTrackerDatabaseProvider)databaseProvider;

        private static string GetKey(int commanderId) => $"EngineeringWishlists_{commanderId}";
        private static string GetDesignsKey(int commanderId) => $"ShipDesigns_{commanderId}";
        private static string GetFootKey(int commanderId) => $"FootWishlists_{commanderId}";

        /// <summary>Always has at least one list.</summary>
        public EngineeringWishlists Load(int commanderId)
        {
            var saved = Read<EngineeringWishlists>(GetKey(commanderId)) ?? new();

            //Lists saved before we had the name that the game uses
            foreach (var item in saved.Lists.SelectMany(x => x.Items).Where(x => x.Blueprint == "Weapon_LongRangeMiningLaser"))
                item.Blueprint = "MiningLaser_LongRange";

            //Blueprints are only missing if a later version of the app saved the list
            foreach (var list in saved.Lists)
            {
                list.Items.RemoveAll(x => !string.IsNullOrEmpty(x.Blueprint) && EngineeringRecipes.GetBlueprint(x.Blueprint) == null);
                list.BrokerItems.RemoveAll(x => TechBrokers.Find(x.Id) == null);
            }

            if (saved.Lists.Count == 0)
                saved.Lists.Add(new() { Name = "Wishlist" });

            saved.Selected = Math.Clamp(saved.Selected, 0, saved.Lists.Count - 1);
            return saved;
        }

        public void Save(int commanderId, EngineeringWishlists wishlists) =>
            databaseProvider.AddSetting(SettingsDTOHelpers.ObjectToJsonStringDto(GetKey(commanderId), wishlists));

        /// <summary>The on foot lists. Always has at least one.</summary>
        public FootWishlists LoadFoot(int commanderId)
        {
            var saved = Read<FootWishlists>(GetFootKey(commanderId)) ?? new();

            foreach (var list in saved.Lists)
            {
                list.Items.RemoveAll(x => FootEngineering.GetGear(x.Gear) == null);

                foreach (var item in list.Items)
                    item.Modifications.RemoveAll(x => FootEngineering.GetModification(FootEngineering.GetGear(item.Gear)!, x) == null);
            }

            if (saved.Lists.Count == 0)
                saved.Lists.Add(new() { Name = "Wishlist" });

            saved.Selected = Math.Clamp(saved.Selected, 0, saved.Lists.Count - 1);
            return saved;
        }

        public void SaveFoot(int commanderId, FootWishlists wishlists) =>
            databaseProvider.AddSetting(SettingsDTOHelpers.ObjectToJsonStringDto(GetFootKey(commanderId), wishlists));

        /// <summary>The ship editor's ships.</summary>
        public ShipDesigns LoadDesigns(int commanderId)
        {
            var saved = Read<ShipDesigns>(GetDesignsKey(commanderId)) ?? new();

            //Blueprints are only missing if a later version of the app saved the ship
            foreach (var module in saved.Ships.SelectMany(x => x.Modules).Where(x => x.Lock == ModuleLock.None && x.Engineering.Blueprint.Length > 0 && EngineeringRecipes.GetBlueprint(x.Engineering.Blueprint) == null))
                module.Engineering = ModuleEngineering.None;

            saved.Selected = Math.Clamp(saved.Selected, 0, Math.Max(0, saved.Ships.Count - 1));
            return saved;
        }

        public void SaveDesigns(int commanderId, ShipDesigns designs) =>
            databaseProvider.AddSetting(SettingsDTOHelpers.ObjectToJsonStringDto(GetDesignsKey(commanderId), designs));

        private T? Read<T>(string key) where T : class
        {
            try
            {
                return SettingsDTOHelpers.SettingDtoToObject<T?>(databaseProvider.GetAllSettings().FirstOrDefault(x => x.Id == key), null);
            }
            catch (JsonException e)
            {
                appLog.Error("Engineering", $"Unable to read saved wishlists: {e.Message}");
                return null;
            }
        }
    }
}
