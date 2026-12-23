using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Models.PowerPlay;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Helpers;

namespace ODEliteTracker.Stores
{
    public sealed partial class PowerPlayDataStore
    {
        public override Dictionary<JournalTypeEnum, bool> EventsToParse
        {
            get => new()
            {
                { JournalTypeEnum.LoadGame,true},
                { JournalTypeEnum.Location,true},
                { JournalTypeEnum.FSDJump, true},
                { JournalTypeEnum.CarrierJump, true},
                { JournalTypeEnum.Powerplay,true},
                { JournalTypeEnum.PowerplayMerits,true },
                { JournalTypeEnum.PowerplayCollect,true },
                { JournalTypeEnum.PowerplayDeliver,true },
                { JournalTypeEnum.PowerplayRank,true },
                { JournalTypeEnum.ShipTargeted,true },
                { JournalTypeEnum.SupercruiseDestinationDrop, true },
                { JournalTypeEnum.SupercruiseEntry, true },
                { JournalTypeEnum.Bounty, true },
                { JournalTypeEnum.FactionKillBond, true },
                { JournalTypeEnum.MissionCompleted,true },
                { JournalTypeEnum.DatalinkScan,true },
                { JournalTypeEnum.DataScanned,true },
                { JournalTypeEnum.SearchAndRescue, true },
                { JournalTypeEnum.MarketSell, true },
                { JournalTypeEnum.SellExplorationData, true },
                { JournalTypeEnum.MultiSellExplorationData, true },
                { JournalTypeEnum.SellOrganicData, true },
                { JournalTypeEnum.HoloscreenHacked, true },
                { JournalTypeEnum.Died, true },
            };
        }

        public override void ParseJournalEvent(JournalEntry evt)
        {
            //If it has been more than 5 seconds since an activity, reset the current
            if (lastActivity != null && evt.TimeStamp - lastActivity >= TimeSpan.FromSeconds(5))
            {
                activities.Clear();
            }

            if (EventsToParse.ContainsKey(evt.EventType) == false)
                return;

            if (GetVisitedCycle(evt.TimeStamp, out DateTime cycle) == false)
                return;

            switch (evt.EventData)
            {
                case LoadGameEvent.LoadGameEventArgs load:
                    odyssey = load.Odyssey;
                    ClearActivities(cycle);
                    if (IsLive)
                    {
                        var currentCycle = EliteHelpers.PreviousThursday();
                        if (currentCycle == this.currentCycle)
                            break;

                        var systemsToRemove = new List<ulong>();
                        foreach (var powerSystem in systems)
                        {
                            if (powerSystem.Value.CycleData.ContainsKey(this.currentCycle) == false)
                            {
                                systemsToRemove.Add(powerSystem.Key);
                            }
                        }

                        foreach (var sys in systemsToRemove)
                        {
                            systems.Remove(sys);
                        }

                        previousCycle = EliteHelpers.PreviousThursday(1);
                        this.currentCycle = currentCycle;
                        nextCycle = EliteHelpers.NextThursday();

                        CyclesUpdated?.Invoke(this, EventArgs.Empty);
                    }
                    break;
                case LocationEvent.LocationEventArgs location:
                    ClearActivities(cycle);
                    if (location.Powers is null || location.Powers.Count == 0)
                    {
                        break;
                    }
                    var system = new PowerPlaySystem(location, cycle);
                    Add_UpdateSystem(system, cycle);
                    break;
                case FSDJumpEvent.FSDJumpEventArgs fsdJump:
                    ClearActivities(cycle);
                    if (fsdJump.Powers is null || fsdJump.Powers.Count == 0)
                    {
                        break;
                    }
                    var ppSystem = new PowerPlaySystem(fsdJump, cycle);
                    Add_UpdateSystem(ppSystem, cycle);
                    break;
                case CarrierJumpEvent.CarrierJumpEventArgs cJump:
                    ClearActivities(cycle);
                    if (cJump.Powers is null || cJump.Powers.Count == 0)
                    {
                        break;
                    }
                    var pSystem = new PowerPlaySystem(cJump, cycle);
                    Add_UpdateSystem(pSystem, cycle);
                    break;
                case PowerplayEvent.PowerplayEventArgs powerplay:
                    pledgeData ??= new(powerplay);
                    pledgeData.Update(powerplay);

                    if (IsLive)
                        PledgeDataUpdated?.Invoke(this, pledgeData);
                    break;
                case PowerplayRankEvent.PowerplayRankEventArgs rank:
                    if (PledgeData == null)
                        break;
                    PledgeData.Rank = rank.Rank;
                    if (IsLive)
                        PledgeDataUpdated?.Invoke(this, PledgeData);
                    break;
                case PowerplayMeritsEvent.PowerplayMeritsEventArgs merits:
                    //#if DEBUG
                    //                    if (systems.TryGetValue(currentSystemAddress, out var csystem))
                    //                    {
                    //                        if (csystem.CycleData.TryGetValue(cycle, out var ppData))
                    //                        {
                    //                            ppData.MeritList.Add(new("Total", merits.MeritsGained));
                    //                        }
                    //                        else
                    //                        {
                    //                            var pdata = new PowerplayCycleData();

                    //                            pdata.MeritList.Add(new("Total", merits.MeritsGained));
                    //                            csystem.CycleData.Add(cycle, pdata);
                    //                        }
                    //                    }
                    //#endif
                    if (systems.TryGetValue(currentSystemAddress, out var powerplaySystem))
                    {
                        UpdatePledgeData(merits);

                        if (powerplaySystem.CycleData.TryGetValue(cycle, out var ppData))
                        {
                            AddMerits(ppData, merits.MeritsGained);
                            UpdateSystemIfLive(powerplaySystem);
                            break;
                        }

                        var data = new PowerplayCycleData();

                        AddMerits(data, merits.MeritsGained);

                        if (powerplaySystem.CycleData.TryAdd(cycle, data))
                        {
                            UpdateSystemIfLive(powerplaySystem);
                        }
                    }
                    break;
                case PowerplayCollectEvent.PowerplayCollectEventArgs powerplayCollect:
                    if (systems.TryGetValue(currentSystemAddress, out system))
                    {
                        var itemName = powerplayCollect.GetTypeCollected();

                        if (system.CycleData.TryGetValue(cycle, out var ppData))
                        {
                            if (ppData.GoodsCollected.ContainsKey(itemName))
                            {
                                ppData.GoodsCollected[itemName] += powerplayCollect.Count;
                                UpdateSystemIfLive(system);
                                break;
                            }

                            if (ppData.GoodsCollected.TryAdd(itemName, powerplayCollect.Count))
                            {
                                UpdateSystemIfLive(system);
                            }
                            break;
                        }
                    }
                    break;
                case PowerplayDeliverEvent.PowerplayDeliverEventArgs powerplayDeliver:
                    if (systems.TryGetValue(currentSystemAddress, out system))
                    {
                        SetActivity(cycle, "Powerplay Deliveries", evt.TimeStamp);
                        var itemName = powerplayDeliver.GetTypeCollected();

                        if (system.CycleData.TryGetValue(cycle, out var ppData))
                        {
                            if (ppData.GoodsDelivered.ContainsKey(itemName))
                            {
                                ppData.GoodsDelivered[itemName] += powerplayDeliver.Count;
                                UpdateSystemIfLive(system);
                                break;
                            }

                            if (ppData.GoodsDelivered.TryAdd(itemName, powerplayDeliver.Count))
                            {
                                UpdateSystemIfLive(system);
                            }
                            break;
                        }
                    }
                    break;
                case ShipTargetedEvent.ShipTargetedEventArgs shipTargeted:
                    if (string.IsNullOrEmpty(shipTargeted.LegalStatus) && shipTargeted.LegalStatus == "Enemy")
                    {
                        SetActivity(cycle, "Enemy Kill", evt.TimeStamp);
                        return;
                    }
                    if (shipTargeted.ScanStage > 2)
                        SetActivity(cycle, "Ship Scans", evt.TimeStamp);
                    break;
                case SupercruiseDestinationDropEvent.SupercruiseDestinationDropEventArgs destinationDropEvent:
                    if (destinationDropEvent.Type.StartsWith("$Warzone_Powerplay"))
                    {
                        inPowerplayCZ = true;
                        SetActivity(cycle, "Enemy CZ Kills", evt.TimeStamp);
                    }
                    break;
                case SupercruiseEntryEvent.SupercruiseEntryEventArgs scEntry:
                    ClearActivities(cycle);
                    break;
                case BountyEvent.BountyEventArgs bnty:
                    SetActivity(cycle, "Bounties", evt.TimeStamp, bnty.Rewards.Count);
                    break;
                case FactionKillBondEvent.FactionKillBondEventArgs factionKillBond:
                    if (string.Equals(factionKillBond.AwardingFaction, pledgeData?.Power))
                    {
                        SetActivity(cycle, "Enemy CZ Kills", evt.TimeStamp);
                    }
                    break;
                case MissionCompletedEvent.MissionCompletedEventArgs missionCompleted:
                    if (missionCompleted.Name.Contains("Mission_Altruism"))
                    {
                        SetActivity(cycle, "Donations", evt.TimeStamp);
                        break;
                    }

                    if (missionCompleted.Name.Contains("Mission_OnFoot_RebootRestore"))
                    {
                        SetActivity(cycle, "Settlement Restore", evt.TimeStamp);
                    }
                    break;
                case DatalinkScanEvent.DatalinkScanEventArgs datalink:
                    if (datalink.Message.Contains("$Datascan_ShipUplink;"))
                        SetActivity(cycle, "Data Link Scans", evt.TimeStamp);
                    break;
                case DataScannedEvent.DataScannedEventArgs datascan:
                    if (datascan.Type.Contains("$Datascan_ShipUplink;"))
                        SetActivity(cycle, "Data Link Scans", evt.TimeStamp);
                    break;
                case SearchAndRescueEvent.SearchAndRescueEventArgs:
                    SetActivity(cycle, "Search & Rescue", evt.TimeStamp);
                    break;
                case MarketSellEvent.MarketSellEventArgs sell:
                    if (sell.AvgPricePaid == 0)
                    {
                        SetActivity(cycle, "Mined Ore Sales", evt.TimeStamp);
                        break;
                    }

                    if (EliteCommodityHelpers.IsRare(sell.Type))
                    {
                        SetActivity(cycle, "Rare Good Sales", evt.TimeStamp);
                        break;
                    }
                    SetActivity(cycle, "Market Sales", evt.TimeStamp);
                    break;
                case SellExplorationDataEvent.SellExplorationDataEventArgs:
                case MultiSellExplorationDataEvent.MultiSellExplorationDataEventArgs:
                    SetActivity(cycle, "Cartographic Data Sales", evt.TimeStamp);
                    break;
                case SellOrganicDataEvent.SellOrganicDataEventArgs:
                    SetActivity(cycle, "Exobiology Sales", evt.TimeStamp);
                    break;
                case HoloscreenHackedEvent.HoloscreenHackedEventArgs:
                    SetActivity(cycle, "Holoscreen Hacks", evt.TimeStamp);
                    break;
                case DiedEvent.DiedEventArgs:
                    ClearActivities(cycle);
                    break;

            }
        }
    }
}
