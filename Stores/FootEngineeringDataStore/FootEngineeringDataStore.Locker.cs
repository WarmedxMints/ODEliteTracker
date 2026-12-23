using EliteJournalReader;
using EliteJournalReader.Events;
using Newtonsoft.Json;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Helpers.Engineering;
using System.Collections.Concurrent;
using System.IO;

namespace ODEliteTracker.Stores
{
    public sealed partial class FootEngineeringDataStore
    {
        public int GetLockerCount(string fdevName) => locker.GetValueOrDefault(fdevName);

        private static ConcurrentDictionary<string, int> NewLocker() => new(StringComparer.OrdinalIgnoreCase);

        private void SetLocker(ShipLockerEvent.ShipLockerEventArgs listed)
        {
            //The journal often leaves the contents out, and they are only in the game's own file
            var full = HasContents(listed) ? listed : ReadFile<ShipLockerEvent.ShipLockerEventArgs>("ShipLocker.json", listed.Timestamp);

            if (full == null || !HasContents(full))
                return;

            //Mission items belong to the mission
            locker = AddUp((full.Items ?? []).Where(x => x.MissionID == 0).Select(x => (x.Name, x.Name_Localised, FootMaterialType.Item, x.Count))
                           .Concat((full.Components ?? []).Select(x => (x.Name, x.Name_Localised, FootMaterialType.Component, x.Count)))
                           .Concat((full.Data ?? []).Where(x => x.MissionID == 0).Select(x => (x.Name, x.Name_Localised, FootMaterialType.Data, x.Count))));
            OnLockerUpdated();
        }

        private static ConcurrentDictionary<string, int> AddUp(IEnumerable<(string Name, string Localised, FootMaterialType Type, int Count)> items)
        {
            var total = NewLocker();

            foreach (var (name, localised, type, count) in items)
            {
                if (string.IsNullOrEmpty(name))
                    continue;

                FootItems.Learn(name, localised, type);
                total[name] = total.GetValueOrDefault(name) + count;
            }

            return total;
        }

        private static bool HasContents(ShipLockerEvent.ShipLockerEventArgs listed) =>
            listed.Items != null || listed.Components != null || listed.Data != null || listed.Consumables != null;

        private T? ReadFile<T>(string file, DateTime timestamp) where T : JournalEventArgs
        {
            var commander = journalManager.SelectedCommander;

            if (commander != null && commander.Id != currentCommanderId)
                return null;

            var folder = string.IsNullOrEmpty(commander?.JournalPath) ? JournalPath.GetJournalPath() : commander.JournalPath;

            try
            {
                using var stream = new FileStream(Path.Combine(folder, file), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                var contents = JsonConvert.DeserializeObject<T>(reader.ReadToEnd());

                //It is replaced each time, and by any other commander, so only this event's contents are safe to use
                return contents?.Timestamp.ToUniversalTime() == timestamp.ToUniversalTime() ? contents : null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                //The next full list will put it right
                return null;
            }
        }

        private void ChangeLocker(IEnumerable<(string Name, int Change)>? changes)
        {
            var changed = false;

            foreach (var (name, change) in changes ?? [])
            {
                if (string.IsNullOrEmpty(name) || change == 0)
                    continue;

                locker[name] = Math.Max(0, locker.GetValueOrDefault(name) + change);
                changed = true;
            }

            if (changed)
                OnLockerUpdated();
        }

        private void SetBackpack(BackpackEvent.BackpackEventArgs listed)
        {
            var full = HasContents(listed) ? listed : ReadFile<BackpackEvent.BackpackEventArgs>("Backpack.json", listed.Timestamp);

            if (full == null || !HasContents(full))
                return;

            backpack = AddUp(WithType(full.Items, FootMaterialType.Item).Concat(WithType(full.Components, FootMaterialType.Component)).Concat(WithType(full.Data, FootMaterialType.Data)));
            OnLockerUpdated();

            static IEnumerable<(string, string, FootMaterialType, int)> WithType(IEnumerable<BackPackItem>? items, FootMaterialType type) =>
                (items ?? []).Where(x => x.MissionID == 0).Select(x => (x.Name, x.Name_Localised, type, x.Count));
        }

        private static bool HasContents(BackpackEvent.BackpackEventArgs listed) =>
            listed.Items != null || listed.Components != null || listed.Data != null || listed.Consumables != null;

        private void ChangeBackpack(BackpackChangeEvent.BackpackChangeEventArgs changed)
        {
            var any = false;

            foreach (var (item, sign) in (changed.Added ?? []).Select(x => (x, 1)).Concat((changed.Removed ?? []).Select(x => (x, -1))))
            {
                //Leaves out consumables
                if (string.IsNullOrEmpty(item.Name) || item.MissionID != 0 || !Enum.TryParse<FootMaterialType>(item.Type, true, out var type))
                    continue;

                FootItems.Learn(item.Name, item.Name_Localised, type);
                backpack[item.Name] = Math.Max(0, backpack.GetValueOrDefault(item.Name) + sign * item.Count);
                any = true;
            }

            if (any)
                OnLockerUpdated();
        }

        private void OnLockerUpdated()
        {
            if (IsLive)
                LockerUpdated.Invoke(this, EventArgs.Empty);
        }
    }
}
