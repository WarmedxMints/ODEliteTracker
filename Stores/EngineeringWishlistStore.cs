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

        /// <summary>Always has at least one list.</summary>
        public EngineeringWishlists Load(int commanderId)
        {
            EngineeringWishlists? saved = null;

            try
            {
                var key = GetKey(commanderId);
                saved = SettingsDTOHelpers.SettingDtoToObject<EngineeringWishlists?>(databaseProvider.GetAllSettings().FirstOrDefault(x => x.Id == key), null);
            }
            catch (JsonException e)
            {
                appLog.Error("Engineering", $"Unable to read saved wishlists: {e.Message}");
            }

            saved ??= new();

            //Blueprints are only missing if a later version of the app saved the list
            foreach (var list in saved.Lists)
                list.Items.RemoveAll(x => EngineeringRecipes.GetBlueprint(x.Blueprint) == null);

            if (saved.Lists.Count == 0)
                saved.Lists.Add(new() { Name = "Wishlist" });

            saved.Selected = Math.Clamp(saved.Selected, 0, saved.Lists.Count - 1);
            return saved;
        }

        public void Save(int commanderId, EngineeringWishlists wishlists) =>
            databaseProvider.AddSetting(SettingsDTOHelpers.ObjectToJsonStringDto(GetKey(commanderId), wishlists));
    }
}
