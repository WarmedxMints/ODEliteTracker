using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Localisation;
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
                case LoadGameEvent.LoadGameEventArgs load: HandleLoadGame(load, cycle); break;
                case LocationEvent.LocationEventArgs location: HandleLocation(location, cycle); break;
                case FSDJumpEvent.FSDJumpEventArgs fsdJump: HandleFSDJump(fsdJump, cycle); break;
                case CarrierJumpEvent.CarrierJumpEventArgs cJump: HandleCarrierJump(cJump, cycle); break;
                case PowerplayEvent.PowerplayEventArgs powerplay: HandlePowerplay(powerplay); break;
                case PowerplayRankEvent.PowerplayRankEventArgs rank: HandlePowerplayRank(rank); break;
                case PowerplayMeritsEvent.PowerplayMeritsEventArgs merits: HandlePowerplayMerits(merits, cycle); break;
                case PowerplayCollectEvent.PowerplayCollectEventArgs powerplayCollect: HandlePowerplayCollect(powerplayCollect, cycle); break;
                case PowerplayDeliverEvent.PowerplayDeliverEventArgs powerplayDeliver: HandlePowerplayDeliver(powerplayDeliver, cycle, evt.TimeStamp); break;
                case ShipTargetedEvent.ShipTargetedEventArgs shipTargeted: HandleShipTargeted(shipTargeted, cycle, evt.TimeStamp); break;
                case SupercruiseDestinationDropEvent.SupercruiseDestinationDropEventArgs destinationDropEvent: HandleSupercruiseDestinationDrop(destinationDropEvent, cycle, evt.TimeStamp); break;
                case SupercruiseEntryEvent.SupercruiseEntryEventArgs: ClearActivities(cycle); break;
                case BountyEvent.BountyEventArgs bnty: SetActivity(cycle, Loc.Later("Bounties"), evt.TimeStamp, bnty.Rewards.Count); break;
                case FactionKillBondEvent.FactionKillBondEventArgs factionKillBond: HandleFactionKillBond(factionKillBond, cycle, evt.TimeStamp); break;
                case MissionCompletedEvent.MissionCompletedEventArgs missionCompleted: HandleMissionCompleted(missionCompleted, cycle, evt.TimeStamp); break;
                case DatalinkScanEvent.DatalinkScanEventArgs datalink: HandleDatalinkScan(datalink, cycle, evt.TimeStamp); break;
                case DataScannedEvent.DataScannedEventArgs datascan: HandleDataScanned(datascan, cycle, evt.TimeStamp); break;
                case SearchAndRescueEvent.SearchAndRescueEventArgs: SetActivity(cycle, Loc.Later("Search & Rescue"), evt.TimeStamp); break;
                case MarketSellEvent.MarketSellEventArgs sell: HandleMarketSell(sell, cycle, evt.TimeStamp); break;
                case SellExplorationDataEvent.SellExplorationDataEventArgs:
                case MultiSellExplorationDataEvent.MultiSellExplorationDataEventArgs: SetActivity(cycle, Loc.Later("Cartographic Data Sales"), evt.TimeStamp); break;
                case SellOrganicDataEvent.SellOrganicDataEventArgs: SetActivity(cycle, Loc.Later("Exobiology Sales"), evt.TimeStamp); break;
                case HoloscreenHackedEvent.HoloscreenHackedEventArgs: SetActivity(cycle, Loc.Later("Holoscreen Hacks"), evt.TimeStamp); break;
                case DiedEvent.DiedEventArgs: ClearActivities(cycle); break;
            }
        }

        private void HandleLoadGame(LoadGameEvent.LoadGameEventArgs load, DateTime cycle)
        {
            odyssey = load.Odyssey;
            ClearActivities(cycle);
            if (IsLive)
            {
                var currentCycle = EliteHelpers.PreviousThursday();
                if (currentCycle == this.currentCycle)
                    return;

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
        }

        private void HandleLocation(LocationEvent.LocationEventArgs location, DateTime cycle)
        {
            ClearActivities(cycle);
            if (location.Powers is null || location.Powers.Count == 0)
            {
                return;
            }
            var system = new PowerPlaySystem(location, cycle);
            Add_UpdateSystem(system, cycle);
        }

        private void HandleFSDJump(FSDJumpEvent.FSDJumpEventArgs fsdJump, DateTime cycle)
        {
            ClearActivities(cycle);
            if (fsdJump.Powers is null || fsdJump.Powers.Count == 0)
            {
                return;
            }
            var ppSystem = new PowerPlaySystem(fsdJump, cycle);
            Add_UpdateSystem(ppSystem, cycle);
        }

        private void HandleCarrierJump(CarrierJumpEvent.CarrierJumpEventArgs cJump, DateTime cycle)
        {
            ClearActivities(cycle);
            if (cJump.Powers is null || cJump.Powers.Count == 0)
            {
                return;
            }
            var pSystem = new PowerPlaySystem(cJump, cycle);
            Add_UpdateSystem(pSystem, cycle);
        }

        private void HandlePowerplay(PowerplayEvent.PowerplayEventArgs powerplay)
        {
            pledgeData ??= new(powerplay);
            pledgeData.Update(powerplay);

            if (IsLive)
                PledgeDataUpdated?.Invoke(this, pledgeData);
        }

        private void HandlePowerplayRank(PowerplayRankEvent.PowerplayRankEventArgs rank)
        {
            if (PledgeData == null)
                return;
            PledgeData.Rank = rank.Rank;
            if (IsLive)
                PledgeDataUpdated?.Invoke(this, PledgeData);
        }

        private void HandlePowerplayMerits(PowerplayMeritsEvent.PowerplayMeritsEventArgs merits, DateTime cycle)
        {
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
                    return;
                }

                var data = new PowerplayCycleData();

                AddMerits(data, merits.MeritsGained);

                if (powerplaySystem.CycleData.TryAdd(cycle, data))
                {
                    UpdateSystemIfLive(powerplaySystem);
                }
            }
        }

        private void HandlePowerplayCollect(PowerplayCollectEvent.PowerplayCollectEventArgs powerplayCollect, DateTime cycle)
        {
            if (systems.TryGetValue(currentSystemAddress, out var system))
            {
                var itemName = powerplayCollect.GetTypeCollected();

                if (system.CycleData.TryGetValue(cycle, out var ppData))
                {
                    if (ppData.GoodsCollected.ContainsKey(itemName))
                    {
                        ppData.GoodsCollected[itemName] += powerplayCollect.Count;
                        UpdateSystemIfLive(system);
                        return;
                    }

                    if (ppData.GoodsCollected.TryAdd(itemName, powerplayCollect.Count))
                    {
                        UpdateSystemIfLive(system);
                    }
                }
            }
        }

        private void HandlePowerplayDeliver(PowerplayDeliverEvent.PowerplayDeliverEventArgs powerplayDeliver, DateTime cycle, DateTime timeStamp)
        {
            if (systems.TryGetValue(currentSystemAddress, out var system))
            {
                SetActivity(cycle, Loc.Later("Powerplay Deliveries"), timeStamp);
                var itemName = powerplayDeliver.GetTypeCollected();

                if (system.CycleData.TryGetValue(cycle, out var ppData))
                {
                    if (ppData.GoodsDelivered.ContainsKey(itemName))
                    {
                        ppData.GoodsDelivered[itemName] += powerplayDeliver.Count;
                        UpdateSystemIfLive(system);
                        return;
                    }

                    if (ppData.GoodsDelivered.TryAdd(itemName, powerplayDeliver.Count))
                    {
                        UpdateSystemIfLive(system);
                    }
                }
            }
        }

        private void HandleShipTargeted(ShipTargetedEvent.ShipTargetedEventArgs shipTargeted, DateTime cycle, DateTime timeStamp)
        {
            if (string.IsNullOrEmpty(shipTargeted.LegalStatus) && shipTargeted.LegalStatus == "Enemy")
            {
                SetActivity(cycle, Loc.Later("Enemy Kill"), timeStamp);
                return;
            }
            if (shipTargeted.ScanStage > 2)
                SetActivity(cycle, Loc.Later("Ship Scans"), timeStamp);
        }

        private void HandleSupercruiseDestinationDrop(SupercruiseDestinationDropEvent.SupercruiseDestinationDropEventArgs destinationDropEvent, DateTime cycle, DateTime timeStamp)
        {
            if (destinationDropEvent.Type.StartsWith("$Warzone_Powerplay"))
            {
                inPowerplayCZ = true;
                SetActivity(cycle, Loc.Later("Enemy CZ Kills"), timeStamp);
            }
        }

        private void HandleFactionKillBond(FactionKillBondEvent.FactionKillBondEventArgs factionKillBond, DateTime cycle, DateTime timeStamp)
        {
            if (string.Equals(factionKillBond.AwardingFaction, pledgeData?.Power))
            {
                SetActivity(cycle, Loc.Later("Enemy CZ Kills"), timeStamp);
            }
        }

        private void HandleMissionCompleted(MissionCompletedEvent.MissionCompletedEventArgs missionCompleted, DateTime cycle, DateTime timeStamp)
        {
            if (missionCompleted.Name.Contains("Mission_Altruism"))
            {
                SetActivity(cycle, Loc.Later("Donations"), timeStamp);
                return;
            }

            if (missionCompleted.Name.Contains("Mission_OnFoot_RebootRestore"))
            {
                SetActivity(cycle, Loc.Later("Settlement Restore"), timeStamp);
            }
        }

        private void HandleDatalinkScan(DatalinkScanEvent.DatalinkScanEventArgs datalink, DateTime cycle, DateTime timeStamp)
        {
            if (datalink.Message.Contains("$Datascan_ShipUplink;"))
                SetActivity(cycle, Loc.Later("Data Link Scans"), timeStamp);
        }

        private void HandleDataScanned(DataScannedEvent.DataScannedEventArgs datascan, DateTime cycle, DateTime timeStamp)
        {
            if (datascan.Type.Contains("$Datascan_ShipUplink;"))
                SetActivity(cycle, Loc.Later("Data Link Scans"), timeStamp);
        }

        private void HandleMarketSell(MarketSellEvent.MarketSellEventArgs sell, DateTime cycle, DateTime timeStamp)
        {
            if (sell.AvgPricePaid == 0)
            {
                SetActivity(cycle, Loc.Later("Mined Ore Sales"), timeStamp);
                return;
            }

            if (EliteCommodityHelpers.IsRare(sell.Type))
            {
                SetActivity(cycle, Loc.Later("Rare Good Sales"), timeStamp);
                return;
            }
            SetActivity(cycle, Loc.Later("Market Sales"), timeStamp);
        }
    }
}
