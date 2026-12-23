using EliteJournalReader;
using EliteJournalReader.Events;
using ODJournalDatabase.JournalManagement;

namespace ODEliteTracker.Stores
{
    public sealed partial class FootEngineeringDataStore
    {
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
    }
}
