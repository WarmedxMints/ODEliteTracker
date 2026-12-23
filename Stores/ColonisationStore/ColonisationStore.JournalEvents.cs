using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Models.Colonisation;
using ODJournalDatabase.JournalManagement;

namespace ODEliteTracker.Stores
{
    public sealed partial class ColonisationStore
    {
        public override Dictionary<JournalTypeEnum, bool> EventsToParse
        {
            get => new()
            {
                { JournalTypeEnum.Location,true},
                { JournalTypeEnum.FSDJump, true},
                { JournalTypeEnum.CarrierJump, true},
                { JournalTypeEnum.ColonisationBeaconDeployed, true},
                { JournalTypeEnum.ColonisationConstructionDepot, true},
                { JournalTypeEnum.ColonisationContribution, true},
                { JournalTypeEnum.ColonisationSystemClaim, true},
                { JournalTypeEnum.ColonisationSystemClaimRelease, true},
                { JournalTypeEnum.Docked, true},
                { JournalTypeEnum.Undocked, true},
                { JournalTypeEnum.Market, true},
                { JournalTypeEnum.MarketSell, true},
                { JournalTypeEnum.CargoTransfer, true},
            };
        }

        public override void ParseJournalEvent(JournalEntry evt)
        {
            if (EventsToParse.ContainsKey(evt.EventType) == false)
                return;

            switch (evt.EventData)
            {
                case LocationEvent.LocationEventArgs location:
                    //Location carries no StationState, so it can't tell a finished port from one under construction
                    currentSystem = new(location);
                    break;
                case FSDJumpEvent.FSDJumpEventArgs fsdJump:
                    currentSystem = new(fsdJump);
                    break;
                case CarrierJumpEvent.CarrierJumpEventArgs carrierJump:
                    currentSystem = new(carrierJump);
                    if (carrierJump.StationType == "FleetCarrier")
                        carrierMarketIDs.Add(carrierJump.MarketID);
                    break;
                case ColonisationBeaconDeployedEvent.ColonisationBeaconDeployedEventArgs:
                    if (currentSystem == null)
                        break;
                    if (commanderSystems.ContainsKey(currentSystem.Address) == false)
                    {
                        var newClaim = new CommanderSystem(currentSystem.Address, currentSystem.Name);
                        lock (dataLock)
                            commanderSystems.TryAdd(currentSystem.Address, newClaim);
                        TriggerNewCommanderSystemIfLive(newClaim);
                    }
                    break;
                case ColonisationSystemClaimEvent.ColonisationSystemClaimEventArgs colonisationSystemClaim:
                    if (commanderSystems.ContainsKey(colonisationSystemClaim.SystemAddress) == false)
                    {
                        var newClaim = new CommanderSystem(colonisationSystemClaim.SystemAddress, colonisationSystemClaim.StarSystem);
                        lock (dataLock)
                            commanderSystems.TryAdd(colonisationSystemClaim.SystemAddress, newClaim);
                        TriggerNewCommanderSystemIfLive(newClaim);
                    }
                    break;
                case ColonisationSystemClaimReleaseEvent.ColonisationSystemClaimReleaseEventArgs colonisationSystemClaimRelease:
                    if (commanderSystems.TryGetValue(colonisationSystemClaimRelease.SystemAddress, out var system))
                    {
                        lock (dataLock)
                            commanderSystems.Remove(colonisationSystemClaimRelease.SystemAddress);
                        if (IsLive)
                            ReleaseCommanderSystem?.Invoke(this, system);
                    }
                    break;
                case ColonisationConstructionDepotEvent.ColonisationConstructionDepotEventArgs depot:
                    if (currentSystem == null)
                        break;

                    LastDockedDepotID = depot.MarketID;
                    LastDockedDepotSystemAddress = currentSystem.Address;
                    var key = Tuple.Create(depot.MarketID, currentSystem.Address);
                    if (depots.TryGetValue(key, out ConstructionDepot? value))
                    {
                        if (value.Update(depot, currentSystem, CurrentStationName))
                        {
                            ActivateDepotIfLive(value);
                            TriggerDepotUpdateIfLive(value);
                        }
                        break;
                    }
                    var newDepot = new ConstructionDepot(depot, currentSystem, CurrentStationName, inactiveDepots.Contains(key));
                    bool added;
                    lock (dataLock)
                        added = depots.TryAdd(key, newDepot);
                    if (added)
                    {
                        ActivateDepotIfLive(newDepot);
                        TriggerNewDepotIfLive(newDepot);
                    }
                    break;
                case ColonisationContributionEvent.ColonisationContributionEventArgs contribution:
                    if (currentSystem == null)
                        break;

                    ulong delivered = 0;

                    foreach (var item in contribution.Contributions)
                    {
                        delivered += item.Amount;
                    }
                    lock (dataLock)
                        constructionDeliveries.Add(new(contribution.Timestamp.ToUniversalTime(), currentSystem.Name, carrierMarketIDs.Contains(contribution.MarketID), delivered));

                    lock (dataLock)
                        constructionTotals[currentSystem.Name] = constructionTotals.GetValueOrDefault(currentSystem.Name) + delivered;
                    break;
                case DockedEvent.DockedEventArgs docked:
                    CurrentStationName = string.IsNullOrEmpty(docked.StationName_Localised) ? docked.StationName : docked.StationName_Localised;
                    dockedMarketID = docked.MarketID;
                    if (docked.StationType == "FleetCarrier")
                        carrierMarketIDs.Add(docked.MarketID);
                    ActivateDepotOnDocking(docked.MarketID, docked.SystemAddress, string.Equals(docked.StationState, "Construction"));
                    break;
                case MarketEvent.MarketEventArgs market:
                    if (market.StationType == "FleetCarrier")
                        carrierMarketIDs.Add(market.MarketID);
                    break;
                case MarketSellEvent.MarketSellEventArgs sell:
                    //Only construction commodities count as delivered, so other stock sold at a carrier's market is ignored
                    if (currentSystem == null || carrierMarketIDs.Contains(sell.MarketID) == false || constructionCommodities.Contains(sell.Type) == false)
                        break;
                    lock (dataLock)
                        constructionDeliveries.Add(new(sell.Timestamp.ToUniversalTime(), currentSystem.Name, true, Convert.ToUInt64(sell.Count)));
                    TriggerDeliveriesUpdatedIfLive();
                    break;
                case CargoTransferEvent.CargoTransferEventArgs cargoTransfer:
                    if (currentSystem == null || carrierMarketIDs.Contains(dockedMarketID) == false || cargoTransfer.Transfers == null)
                        break;
                    foreach (var transfer in cargoTransfer.Transfers.Where(x => x.Direction == CargoTransferDirection.ToCarrier && constructionCommodities.Contains(x.Type)))
                    {
                        lock (dataLock)
                            constructionDeliveries.Add(new(cargoTransfer.Timestamp.ToUniversalTime(), currentSystem.Name, true, Convert.ToUInt64(transfer.Count)));
                    }
                    TriggerDeliveriesUpdatedIfLive();
                    break;
                case UndockedEvent.UndockedEventArgs:
                    CurrentStationName = string.Empty;
                    dockedMarketID = 0;
                    break;
            }
        }
    }
}
