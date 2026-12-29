using EliteJournalReader;
using EliteJournalReader.Events;
using Newtonsoft.Json;
using ODEliteTracker.Database;
using ODEliteTracker.Models.Engineering;
using ODJournalDatabase.Database.DTOs;
using ODMVVM.Events;
using ODMVVM.Helpers.Engineering;
using System.Collections.Immutable;

namespace ODEliteTracker.Stores
{
    //What the commander has had from technology brokers. The game never lists this, so it is from every journal and what they own
    public sealed partial class EngineeringDataStore
    {
        //Replaced whole, as these are read by the view
        private ImmutableList<BrokerDeal> brokerDeals = [];
        private ImmutableHashSet<string> ownedUnlocks = [];
        private MarkedUnlocks markedUnlocks = new();

        public ODEventHandler BrokersUpdated = new();

        private static string GetMarkedKey(int commanderId) => $"TechBrokerUnlocks_{commanderId}";

        /// <summary>Everything recorded for an item, oldest first.</summary>
        public IEnumerable<BrokerDeal> GetDeals(BrokerItem item) => brokerDeals.Where(x => x.Id == item.Id).OrderBy(x => x.Time);

        /// <summary>Whether an item is known to be unlocked. Never says that it is locked, as journals can be missing.</summary>
        public BrokerUnlock GetUnlock(BrokerItem item) =>
            item.IsPurchase ? BrokerUnlock.None
            : GetDeals(item).FirstOrDefault() is { } deal ? new(BrokerProof.Recorded, deal.Time)
            : ownedUnlocks.Contains(item.Id) ? new(BrokerProof.Owned)
            : markedUnlocks.Items.Contains(item.Id) ? new(BrokerProof.Marked)
            : BrokerUnlock.None;

        public void MarkUnlocked(BrokerItem item, bool unlocked)
        {
            if (currentCommanderId < 0 || !(unlocked ? markedUnlocks.Items.Add(item.Id) : markedUnlocks.Items.Remove(item.Id)))
                return;

            databaseProvider.AddSetting(SettingsDTOHelpers.ObjectToJsonStringDto(GetMarkedKey(currentCommanderId), markedUnlocks));
            BrokersUpdated.Invoke(this, EventArgs.Empty);
        }

        private void ClearBrokers()
        {
            brokerDeals = [];
            ownedUnlocks = [];
            markedUnlocks = new();
        }

        private void LoadBrokers()
        {
            var deals = new List<BrokerDeal>();

            foreach (var entry in databaseProvider.GetEventData(currentCommanderId, JournalTypeEnum.TechnologyBroker))
            {
                if (Read<TechnologyBrokerEvent.TechnologyBrokerEventArgs>(entry) is { } broker && GetDeal(broker) is { } deal)
                    deals.Add(deal);
            }

            brokerDeals = [.. deals.Distinct()];

            foreach (var entry in databaseProvider.GetEventData(currentCommanderId, JournalTypeEnum.ModuleBuy))
            {
                //Nearly all are ordinary modules, and reading only the name is much quicker
                if (TechBrokers.FindUnlock(GetBoughtItem(entry)) != null && Read<ModuleBuyEvent.ModuleBuyEventArgs>(entry) is { } bought)
                    NoteBought(bought);
            }

            if (databaseProvider.GetLatestEvent(currentCommanderId, JournalTypeEnum.StoredModules) is { } latest && Read<StoredModulesEvent.StoredModulesEventArgs>(latest.EventData) is { } stored)
                NoteStored(stored);

            markedUnlocks = Read<MarkedUnlocks>(databaseProvider.GetAllSettings().FirstOrDefault(x => x.Id == GetMarkedKey(currentCommanderId))?.StringValue) ?? new();
        }

        private static T? Read<T>(string? json) where T : class
        {
            try
            {
                return string.IsNullOrEmpty(json) ? null : JsonConvert.DeserializeObject<T>(json);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static string? GetBoughtItem(string entry)
        {
            const string property = "\"BuyItem\":\"";
            var start = entry.IndexOf(property, StringComparison.Ordinal);

            if (start < 0)
                return null;

            start += property.Length;
            var end = entry.IndexOf('"', start);
            return end < 0 ? null : entry[start..end];
        }

        private static BrokerDeal? GetDeal(TechnologyBrokerEvent.TechnologyBrokerEventArgs broker)
        {
            var items = broker.ItemsUnlocked?.Select(x => x.Name) ?? [broker.ItemUnlocked];
            var paid = (broker.Materials ?? []).Select(x => (x.Name, x.Count)).Concat((broker.Commodities ?? []).Select(x => (x.Name, x.Count)));
            return TechBrokers.FindDeal(items.Where(x => !string.IsNullOrEmpty(x)), paid) is { } item ? new(item.Id, broker.Timestamp) : null;
        }

        private void NoteDeal(TechnologyBrokerEvent.TechnologyBrokerEventArgs broker)
        {
            //The history that is read at the start has some of these again
            if (GetDeal(broker) is not { } deal || brokerDeals.Contains(deal))
                return;

            brokerDeals = brokerDeals.Add(deal);
            OnBrokersChanged();
        }

        //Merc coin versions don't need the ordinary one to be unlocked
        private void NoteBought(ModuleBuyEvent.ModuleBuyEventArgs bought)
        {
            if (bought.BuyMercCoinsPrice == 0)
                NoteOwned([TechBrokers.FindUnlock(bought.BuyItem)]);
        }

        private void NoteStored(StoredModulesEvent.StoredModulesEventArgs stored) =>
            NoteOwned((stored.Items ?? []).Where(x => x.BuyMercCoinsPrice is null or 0).Select(x => TechBrokers.FindUnlock(x.Name, x.EngineerModifications)));

        private void NoteOwned(IEnumerable<BrokerItem?> found)
        {
            var updated = ownedUnlocks.Union(found.OfType<BrokerItem>().Select(x => x.Id));

            if (updated.Count == ownedUnlocks.Count)
                return;

            ownedUnlocks = updated;
            OnBrokersChanged();
        }

        private void OnBrokersChanged()
        {
            if (IsLive)
                BrokersUpdated.Invoke(this, EventArgs.Empty);
        }
    }
}
