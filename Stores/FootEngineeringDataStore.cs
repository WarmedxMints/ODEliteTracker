using EliteJournalReader;
using EliteJournalReader.Events;
using Newtonsoft.Json;
using ODEliteTracker.Models.Engineering;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;
using ODMVVM.Helpers.Engineering;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;

namespace ODEliteTracker.Stores
{
    /// <summary>
    /// What the commander has for on foot engineering: the ship locker, backpack, suits, weapons and loadouts.
    /// The game has no event for a modification being done. The locker is listed on the way out, and the modification with the next loadout.
    /// </summary>
    public sealed class FootEngineeringDataStore : LogProcessorBase
    {
        public FootEngineeringDataStore(IManageJournalEvents journalManager)
        {
            this.journalManager = journalManager;
            this.journalManager.RegisterLogProcessor(this);
        }

        private readonly IManageJournalEvents journalManager;
        private int currentCommanderId = -1;

        //Replaced whole so that a view never reads a half filled list
        private ConcurrentDictionary<string, int> locker = NewLocker();
        private ConcurrentDictionary<string, int> backpack = NewLocker();
        private ConcurrentDictionary<long, OwnedFootGear> gear = new();
        private ConcurrentDictionary<long, FootLoadout> loadouts = new();

        public IEnumerable<OwnedFootGear> Gear => gear.Values;
        public IEnumerable<FootLoadout> Loadouts => loadouts.Values;
        /// <summary>The loadout last worn, or null if not known.</summary>
        public long? CurrentLoadoutId { get; private set; }

        /// <summary>What is in the ship locker, by journal name.</summary>
        public IReadOnlyDictionary<string, int> Locker => locker;
        /// <summary>What is being carried, by journal name. It goes in the locker when boarding.</summary>
        public IReadOnlyDictionary<string, int> Backpack => backpack;

        /// <summary>For the ship locker and the backpack.</summary>
        public ODEventHandler LockerUpdated = new();
        public ODEventHandler GearUpdated = new();

        public override string StoreName => "Foot Engineering";

        private static readonly Dictionary<JournalTypeEnum, bool> _eventsToParse = new()
        {
            { JournalTypeEnum.ShipLocker, true },
            { JournalTypeEnum.Backpack, true },
            { JournalTypeEnum.BackpackChange, true },
            { JournalTypeEnum.BuyMicroResources, true },
            { JournalTypeEnum.SellMicroResources, true },
            { JournalTypeEnum.TradeMicroResources, true },
            { JournalTypeEnum.BuySuit, true },
            { JournalTypeEnum.SellSuit, true },
            { JournalTypeEnum.UpgradeSuit, true },
            { JournalTypeEnum.BuyWeapon, true },
            { JournalTypeEnum.SellWeapon, true },
            { JournalTypeEnum.UpgradeWeapon, true },
            { JournalTypeEnum.SuitLoadout, true },
            { JournalTypeEnum.CreateSuitLoadout, true },
            { JournalTypeEnum.SwitchSuitLoadout, true },
            { JournalTypeEnum.RenameSuitLoadout, true },
            { JournalTypeEnum.DeleteSuitLoadout, true },
            { JournalTypeEnum.LoadoutEquipModule, true },
            { JournalTypeEnum.LoadoutRemoveModule, true },
        };
        public override Dictionary<JournalTypeEnum, bool> EventsToParse => _eventsToParse;

        public int GetLockerCount(string fdevName) => locker.GetValueOrDefault(fdevName);

        public override void RunBeforeParsingHistory(int currentCmdrId) => currentCommanderId = currentCmdrId;

        //The game never lists every suit and weapon, so they have to be followed from the start
        public override DateTime GetJournalAge(DateTime defaultAge) => DateTime.MinValue;

        public override void ClearData()
        {
            IsLive = false;
            locker = NewLocker();
            backpack = NewLocker();
            gear = new();
            loadouts = new();
            CurrentLoadoutId = null;
        }

        public override void Dispose()
        {
            journalManager.UnregisterLogProcessor(this);
        }

        public override void ParseJournalEvent(JournalEntry evt)
        {
            switch (evt.EventData)
            {
                case ShipLockerEvent.ShipLockerEventArgs listed:
                    SetLocker(listed);
                    break;
                case BackpackEvent.BackpackEventArgs listed:
                    SetBackpack(listed);
                    break;
                case BackpackChangeEvent.BackpackChangeEventArgs changed:
                    ChangeBackpack(changed);
                    break;
                case BuyMicroResourcesEvent.BuyMicroResourcesEventArgs bought:
                    //Older journals have an event for each item
                    ChangeLocker(bought.MicroResources?.Select(x => (x.Name, x.Count)) ?? [(bought.Name, bought.Count)]);
                    break;
                case SellMicroResourcesEvent.SellMicroResourcesEventArgs sold:
                    ChangeLocker(sold.MicroResources?.Select(x => (x.Name, -x.Count)));
                    break;
                case TradeMicroResourcesEvent.TradeMicroResourcesEventArgs trade:
                    ChangeLocker((trade.Offered ?? []).Select(x => (x.Name, -x.Count)).Append((trade.Received, trade.Count)));
                    break;
                case BuySuitEvent.BuySuitEventArgs suit:
                    SetGear(suit.SuitID, suit.Name, null, suit.SuitMods ?? []);
                    OnGearUpdated();
                    break;
                case BuyWeaponEvent.BuyWeaponEventArgs weapon:
                    SetGear(weapon.SuitModuleID, weapon.Name, GetGrade(weapon.Class) ?? 1, weapon.WeaponMods ?? []);
                    OnGearUpdated();
                    break;
                case SellSuitEvent.SellSuitEventArgs suit:
                    gear.TryRemove(suit.SuitID, out _);
                    OnGearUpdated();
                    break;
                case SellWeaponEvent.SellWeaponEventArgs weapon:
                    gear.TryRemove(weapon.SuitModuleID, out _);
                    OnGearUpdated();
                    break;
                case UpgradeSuitEvent.UpgradeSuitEventArgs suit:
                    //The name is still for the grade before
                    SetGear(suit.SuitID, suit.Name, suit.Class, null);
                    ChangeLocker(suit.Resources?.Select(x => (x.Name, -x.Count)));
                    OnGearUpdated();
                    break;
                case UpgradeWeaponEvent.UpgradeWeaponEventArgs weapon:
                    SetGear(weapon.SuitModuleID, weapon.Name, weapon.Class, null);
                    ChangeLocker(weapon.Resources?.Select(x => (x.Name, -x.Count)));
                    OnGearUpdated();
                    break;
                case SuitLoadoutEvent.SuitLoadoutEventArgs x:
                    SetLoadout(x.LoadoutID, x.LoadoutName, x.SuitID, x.SuitName, x.SuitMods, x.Modules);
                    SetCurrentLoadout(x.LoadoutID);
                    break;
                case SwitchSuitLoadoutEvent.SwitchSuitLoadoutEventArgs x:
                    SetLoadout(x.LoadoutID, x.LoadoutName, x.SuitID, x.SuitName, x.SuitMods, x.Modules);
                    SetCurrentLoadout(x.LoadoutID);
                    break;
                case CreateSuitLoadoutEvent.CreateSuitLoadoutEventArgs x:
                    SetLoadout(x.LoadoutID, x.LoadoutName, x.SuitID, x.SuitName, x.SuitMods, x.Modules);
                    OnGearUpdated();
                    break;
                case RenameSuitLoadoutEvent.RenameSuitLoadoutEventArgs x:
                    if (loadouts.TryGetValue(x.LoadoutID, out var renamed))
                        loadouts[x.LoadoutID] = renamed with { Name = x.LoadoutName ?? string.Empty };
                    OnGearUpdated();
                    break;
                case DeleteSuitLoadoutEvent.DeleteSuitLoadoutEventArgs x:
                    loadouts.TryRemove(x.LoadoutID, out _);
                    OnGearUpdated();
                    break;
                case LoadoutEquipModuleEvent.LoadoutEquipModuleEventArgs x:
                    SetGear(x.SuitModuleID, x.ModuleName, GetGrade(x.Class), x.WeaponMods);
                    if (loadouts.TryGetValue(x.LoadoutID, out var equipped) && !equipped.GearIds.Contains(x.SuitModuleID))
                        loadouts[x.LoadoutID] = equipped with { GearIds = [.. equipped.GearIds, x.SuitModuleID] };
                    OnGearUpdated();
                    break;
                case LoadoutRemoveModuleEvent.LoadoutRemoveModuleEventArgs x:
                    if (loadouts.TryGetValue(x.LoadoutID, out var removed))
                        loadouts[x.LoadoutID] = removed with { GearIds = [.. removed.GearIds.Where(y => y != x.SuitModuleID)] };
                    OnGearUpdated();
                    break;
            }
        }

        #region Suits and weapons
        private static int? GetGrade(string? grade) => int.TryParse(grade, out var parsed) ? parsed : null;

        /// <param name="grade">Null to use the one in the name, or the last one known.</param>
        /// <param name="modifications">Null if the event doesn't list them.</param>
        private void SetGear(long id, string? fdevName, int? grade, IReadOnlyList<string>? modifications)
        {
            //Leaves out the flight suit, which can't be upgraded
            if (FootEngineering.GetGear(fdevName) is not { } known)
                return;

            var previous = gear.GetValueOrDefault(id);
            gear[id] = new(id, known.FDEVName, grade ?? FootEngineering.SplitClass(fdevName).Grade ?? previous?.Grade ?? 1, modifications ?? previous?.Modifications ?? []);
        }

        private void SetLoadout(long id, string? name, long suitId, string? suitName, IReadOnlyList<string>? suitMods, IReadOnlyList<SuitModule>? modules)
        {
            SetGear(suitId, suitName, null, suitMods);

            foreach (var module in modules ?? [])
                SetGear(module.SuitModuleID, module.ModuleName, GetGrade(module.Class), module.WeaponMods);

            //Nothing in the flight suit can be engineered
            if (gear.ContainsKey(suitId))
                loadouts[id] = new(id, name ?? string.Empty, suitId, [suitId, .. (modules ?? []).Select(x => x.SuitModuleID)]);
        }

        private void SetCurrentLoadout(long id)
        {
            CurrentLoadoutId = loadouts.ContainsKey(id) ? id : null;
            OnGearUpdated();
        }

        private void OnGearUpdated()
        {
            if (IsLive)
                GearUpdated.Invoke(this, EventArgs.Empty);
        }
        #endregion

        #region Locker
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
        #endregion
    }
}
