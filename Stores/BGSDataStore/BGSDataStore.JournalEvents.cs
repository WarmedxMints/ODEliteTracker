using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Helpers;
using ODEliteTracker.Models.BGS;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Missions;
using ODJournalDatabase.JournalManagement;

namespace ODEliteTracker.Stores
{
    public sealed partial class BGSDataStore
    {
        public override Dictionary<JournalTypeEnum, bool> EventsToParse
        {
            get => new()
            {
                { JournalTypeEnum.LoadGame,true},
                { JournalTypeEnum.Location,true},
                { JournalTypeEnum.Embark, true},
                { JournalTypeEnum.Disembark, true},
                { JournalTypeEnum.JoinACrew, true},
                { JournalTypeEnum.QuitACrew, true},
                { JournalTypeEnum.FSDJump, true},
                { JournalTypeEnum.CarrierJump, true},
                { JournalTypeEnum.MissionAbandoned, true},
                { JournalTypeEnum.MissionAccepted, true},
                { JournalTypeEnum.MissionCompleted, true},
                { JournalTypeEnum.MissionFailed, true},
                { JournalTypeEnum.MissionRedirected, true},
                { JournalTypeEnum.Missions, true},
                { JournalTypeEnum.Docked, true},
                { JournalTypeEnum.Undocked, true},
                { JournalTypeEnum.FactionKillBond, true},
                { JournalTypeEnum.RedeemVoucher, true},
                { JournalTypeEnum.MarketBuy, true},
                { JournalTypeEnum.MarketSell, true},
                { JournalTypeEnum.CommitCrime, true},
                { JournalTypeEnum.SellExplorationData, true},
                { JournalTypeEnum.MultiSellExplorationData, true},
                { JournalTypeEnum.SearchAndRescue, true},
                { JournalTypeEnum.SupercruiseDestinationDrop, true},
                { JournalTypeEnum.SupercruiseEntry, true},
                { JournalTypeEnum.ShipTargeted, true},
                { JournalTypeEnum.DataScanned, true},
                { JournalTypeEnum.Shutdown, true},
                { JournalTypeEnum.Music, true},
                { JournalTypeEnum.Fileheader, true},
                { JournalTypeEnum.ApproachSettlement, true},
            };
        }

        public override void ParseJournalEvent(JournalEntry evt)
        {
            if (EventsToParse.ContainsKey(evt.EventType) == false)
                return;

            crew.Update(evt);

            switch (evt.EventData)
            {
                case FileheaderEvent.FileheaderEventArgs file:
                    //CheckForCZ(file.Timestamp);
                    czManager.Reset();
                    break;
                case LoadGameEvent.LoadGameEventArgs load:
                    odyssey = load.Odyssey;
                    settlementActivity.Reset();
                    //czManager.Reset();
                    CheckForCZ(load.Timestamp);
                    if (IsLive)
                        UpdatePreviousThursday();
                    break;
                case LocationEvent.LocationEventArgs location:
                    CurrentSystemAddress = location.SystemAddress;
                    CurrentSystemName = location.StarSystem;

                    if (string.IsNullOrEmpty(location.StationName) == false)
                    {
                        CurrentStationName = location.StationName;
                        CurrentMarketID = location.MarketID;
                    }

                    //Ignore systems with less than 2 factions
                    if (location.Factions is null || location.Factions.Count < 2)
                    {
                        currentSystem = null;
                        break;
                    }

                    var system = new BGSStarSystem(location);
                    TryAddSystem(system, location.Timestamp);

                    if (string.IsNullOrEmpty(location.StationName)
                        || string.IsNullOrEmpty(location.StationFaction?.Name)
                        || !sharedData.Factions.TryGetValue(location.StationFaction.Name, out var faction))
                    {
                        break;
                    }

                    currentStation = new Station(location, faction, system);
                    break;
                case FSDJumpEvent.FSDJumpEventArgs fsdJump:
                    shipTargets.Clear();
                    settlementActivity.Reset();
                    CurrentSystemAddress = fsdJump.SystemAddress;
                    CurrentSystemName = fsdJump.StarSystem;
                    CheckForCZ(fsdJump.Timestamp);
                    //Ignore systems with less than 2 factions
                    if (fsdJump.Factions is null || fsdJump.Factions.Count < 2)
                    {
                        currentSystem = null;
                        break;
                    }
                    var nSystem = new BGSStarSystem(fsdJump);

                    TryAddSystem(nSystem, fsdJump.Timestamp);
                    break;
                case CarrierJumpEvent.CarrierJumpEventArgs carrierJump:
                    CurrentSystemAddress = carrierJump.SystemAddress;
                    CurrentSystemName = carrierJump.StarSystem;

                    if (string.IsNullOrEmpty(carrierJump.StationName) == false)
                    {
                        CurrentStationName = carrierJump.StationName;
                        CurrentMarketID = carrierJump.MarketID;
                    }

                    //Ignore systems with less than 2 factions
                    if (carrierJump.Factions is null || carrierJump.Factions.Count < 2)
                    {
                        currentSystem = null;
                        break;
                    }

                    var cSystem = new BGSStarSystem(carrierJump);
                    TryAddSystem(cSystem, carrierJump.Timestamp);

                    if (string.IsNullOrEmpty(carrierJump.StationName)
                         || string.IsNullOrEmpty(carrierJump.StationFaction?.Name)
                        || !sharedData.Factions.TryGetValue(carrierJump.StationFaction.Name, out var fctn))
                    {
                        break;
                    }

                    currentStation = new Station(carrierJump, fctn, cSystem);
                    break;
                case MissionAcceptedEvent.MissionAcceptedEventArgs accepted:
                    if (string.IsNullOrEmpty(CurrentStationName))
                    {
                        break;
                    }

                    var mission = new BGSMission(accepted,
                                                      CurrentSystemAddress,
                                                      CurrentSystemName,
                                                      CurrentMarketID,
                                                      CurrentStationName,
                                                      odyssey);

                    missions.Add(mission);
                    UpdateMissionIfLive(mission);
                    break;
                case MissionRedirectedEvent.MissionRedirectedEventArgs redirected:
                    var rMission = missions.FirstOrDefault(x => x.MissionID == redirected.MissionID);
                    if (rMission != null)
                    {
                        rMission.CurrentState = MissionState.Redirected;
                        UpdateMissionIfLive(rMission);
                    }
                    break;
                case MissionCompletedEvent.MissionCompletedEventArgs completed:
                    var cMission = missions.FirstOrDefault(x => x.MissionID == completed.MissionID);
                    if (cMission != null)
                    {
                        cMission.CurrentState = MissionState.Completed;
                        cMission.CompletionTime = completed.Timestamp;
                        cMission.Reward = completed.Reward == 0 ? -completed.Donated : completed.Reward;
                        cMission.ApplyFactionEffects(completed.FactionEffects);

                        UpdateMissionIfLive(cMission);
                    }
                    break;
                case MissionFailedEvent.MissionFailedEventArgs missionFailed:
                    var fMission = missions.FirstOrDefault(x => x.MissionID == missionFailed.MissionID);
                    if (fMission != null)
                    {
                        fMission.CurrentState = MissionState.Failed;
                        fMission.CompletionTime = missionFailed.Timestamp;
                        fMission.Reward = 0;
                        UpdateMissionIfLive(fMission);
                    }
                    break;
                case MissionAbandonedEvent.MissionAbandonedEventArgs abandoned:
                    var aMission = missions.FirstOrDefault(x => x.MissionID == abandoned.MissionID);
                    if (aMission != null)
                    {
                        aMission.CurrentState = MissionState.Abandoned;
                        aMission.CompletionTime = abandoned.Timestamp;
                        aMission.Reward = 0;
                        UpdateMissionIfLive(aMission);
                    }
                    break;
                case MissionsEvent.MissionsEventArgs missionsEvt:
                    //The list is often empty aboard someone else's ship. The full one is sent again in our own
                    if (crew.AboardOtherShip)
                        break;
                    //Check if we've started an operation and shouldn't check for missions to be removed
                    if (missionsEvt.Active.Count == 1 && missionsEvt.Failed.Count == 0 && missionsEvt.Complete.Count == 0
                        && missionsEvt.Active[0].Expires == 0)
                    {
                        break;
                    }
                    //check failed
                    foreach (var failed in missionsEvt.Failed)
                    {
                        var failMission = missions.FirstOrDefault(x => x.MissionID == failed.MissionID);
                        if (failMission != null)
                        {
                            failMission.CurrentState = MissionState.Failed;
                            failMission.CompletionTime = missionsEvt.Timestamp;
                            failMission.Reward = 0;

                            if (systems.TryGetValue(failMission.OriginSystemAddress, out var sys))
                            {
                                sys.AddMissionTick(missionsEvt.Timestamp);
                            }
                        }
                    }

                    var missionsToRemove = missions.Where(x => x.CurrentState <= MissionState.Redirected).ToList();

                    if (missionsToRemove.Count == 0)
                        break;

                    var evtMissions = new List<Mission>();

                    evtMissions.AddRange(missionsEvt.Active);
                    evtMissions.AddRange(missionsEvt.Complete);

                    foreach (var m in missionsToRemove)
                    {
                        var mis = evtMissions.Count == 0 ? null : evtMissions.FirstOrDefault(x => x.MissionID == m.MissionID);

                        if (mis == null)
                        {
                            missions.Remove(m);
                        }
                    }

                    if (IsLive)
                        MissionsUpdatedEvent?.Invoke(this, EventArgs.Empty);
                    break;
                case DockedEvent.DockedEventArgs docked:
                    if (!docked.HasStationDetails())
                        break;
                    CurrentStationName = string.IsNullOrEmpty(docked.StationName_Localised) ? docked.StationName : docked.StationName_Localised;
                    CurrentSystemAddress = docked.SystemAddress;
                    CurrentSystemName = docked.StarSystem;
                    CurrentMarketID = docked.MarketID;
                    CheckForNewTick();

                    if (string.IsNullOrEmpty(docked.StationName)
                         || string.IsNullOrEmpty(docked.StationFaction?.Name)
                        || !sharedData.Factions.TryGetValue(docked.StationFaction.Name, out var statinFaction))
                    {
                        break;
                    }
                    if (currentSystem != null)
                    {
                        currentStation = new Station(docked, statinFaction, currentSystem, CurrentStationName);
                        UpdateStationIfLive(currentStation);
                    }
                    break;
                case UndockedEvent.UndockedEventArgs undocked:
                    CurrentStationName = string.Empty;
                    CurrentMarketID = 0;
                    currentStation = null;
                    UpdateStationIfLive(currentStation);
                    break;
                case FactionKillBondEvent.FactionKillBondEventArgs factionKillBond:
                    czManager.OnEarnedBonds(factionKillBond.Reward, factionKillBond.AwardingFaction);
                    settlementActivity.OnFactionKillBond(factionKillBond);
                    break;
                case RedeemVoucherEvent.RedeemVoucherEventArgs redeemVoucher:
                    if (currentSystem == null)
                        break;
                    if (redeemVoucher.Factions == null || redeemVoucher.Factions.Count == 0)
                    {
                        if (string.IsNullOrEmpty(redeemVoucher.Faction))
                            break;

                        currentSystem
                            .VoucherClaims
                            .Add(new VoucherClaim(redeemVoucher.Type, redeemVoucher.Faction, redeemVoucher.Amount, redeemVoucher.Timestamp));

                        if (IsLive)
                            VouchersClaimedEvent?.Invoke(this, currentSystem);
                        break;
                    }

                    foreach (var fct1 in redeemVoucher.Factions)
                    {
                        if (string.IsNullOrEmpty(fct1.Faction))
                            continue;
                        currentSystem
                            .VoucherClaims
                            .Add(new VoucherClaim(redeemVoucher.Type, fct1, redeemVoucher.Timestamp));
                    }

                    if (IsLive)
                        VouchersClaimedEvent?.Invoke(this, currentSystem);
                    break;
                case MarketBuyEvent.MarketBuyEventArgs marketBuy:
                    if (currentSystem == null || currentStation == null || currentStation.MarketID != marketBuy.MarketID)
                        break;

                    currentSystem.Transactions.Add(new(marketBuy, currentStation.StationFaction));
                    UpdateSystemIfLive(currentSystem);
                    break;
                case MarketSellEvent.MarketSellEventArgs marketSell:
                    if (currentSystem == null || currentStation == null || currentStation.MarketID != marketSell.MarketID)
                        break;

                    currentSystem.Transactions.Add(new(marketSell, currentStation.StationFaction));
                    UpdateSystemIfLive(currentSystem);
                    break;
                case CommitCrimeEvent.CommitCrimeEventArgs commitCrime:
                    if (currentSystem == null || commitCrime.CrimeType?.Contains("murder") != true)
                        return;

                    var victimFaction = GetVictimFaction(commitCrime);
                    if (sharedData.Factions.TryGetValue(victimFaction, out var value))
                    {
                        var crime = new SystemCrime(commitCrime, value);

                        currentSystem.Crimes.Add(crime);
                        UpdateSystemIfLive(currentSystem);
                    }
                    settlementActivity.OnCommitCrime(commitCrime);
                    break;
                case SellExplorationDataEvent.SellExplorationDataEventArgs sellData:
                    if (currentSystem == null || currentStation == null)
                        return;

                    if (sharedData.Factions.TryGetValue(currentStation.StationFaction.Name, out var fct))
                    {

                        currentSystem.CartoData.Add(new(sellData, fct));
                        UpdateSystemIfLive(currentSystem);
                    }
                    break;
                case MultiSellExplorationDataEvent.MultiSellExplorationDataEventArgs m_sellData:
                    if (currentSystem == null || currentStation == null)
                        return;

                    if (sharedData.Factions.TryGetValue(currentStation.StationFaction.Name, out var factn))
                    {

                        currentSystem.CartoData.Add(new(m_sellData, factn));
                        UpdateSystemIfLive(currentSystem);
                    }
                    break;
                case SearchAndRescueEvent.SearchAndRescueEventArgs searchAndRescueData:
                    if (currentSystem == null || currentStation == null || currentStation.MarketID != searchAndRescueData.MarketID)
                        return;

                    if (sharedData.Factions.TryGetValue(currentStation.StationFaction.Name, out var _factn))
                    {
                        currentSystem.SearchAndRescueData.Add(new(searchAndRescueData, _factn));
                        UpdateSystemIfLive(currentSystem);
                    }
                    break;
                case SupercruiseDestinationDropEvent.SupercruiseDestinationDropEventArgs scDestDrop:
                    currentSuperCruiseDestination = scDestDrop.Type;
                    shipTargets.Clear();
                    czManager.OnDestinationDrop(scDestDrop.Type);
                    break;
                case SupercruiseEntryEvent.SupercruiseEntryEventArgs scEntry:
                    CurrentStationName = string.Empty;
                    CurrentMarketID = 0;
                    currentStation = null;
                    UpdateStationIfLive(currentStation);
                    currentSuperCruiseDestination = null;
                    shipTargets.Clear();
                    settlementActivity.Reset();
                    CheckForCZ(scEntry.Timestamp);
                    break;
                case ShipTargetedEvent.ShipTargetedEventArgs shipTargetedData:
                    if (string.IsNullOrEmpty(shipTargetedData.Faction))
                        break;

                    var name = shipTargetedData.PilotName_Localised ?? shipTargetedData.PilotName;

                    if (shipTargets.ContainsKey(name))
                    {
                        shipTargets[name] = shipTargetedData.Faction;
                        return;
                    }
                    shipTargets.TryAdd(shipTargetedData.PilotName_Localised ?? shipTargetedData.PilotName, shipTargetedData.Faction);
                    break;
                case MusicEvent.MusicEventArgs music:
                    if (string.Equals(music.MusicTrack, "MainMenu") == false)
                    {
                        break;
                    }
                    CheckForCZ(music.Timestamp);
                    currentSystem = null;
                    CurrentSystemAddress = 0;
                    CurrentSystemName = string.Empty;
                    CurrentStationName = string.Empty;
                    currentStation = null;
                    break;
                case ShutdownEvent.ShutdownEventArgs shutdown:
                    CheckForCZ(shutdown.Timestamp);
                    currentSystem = null;
                    CurrentSystemAddress = 0;
                    CurrentSystemName = string.Empty;
                    CurrentStationName = string.Empty;
                    currentStation = null;
                    break;
                case ApproachSettlementEvent.ApproachSettlementEventArgs approachSettlement:
                    CurrentStationName = approachSettlement.Name;
                    CurrentSystemAddress = approachSettlement.SystemAddress;
                    CurrentMarketID = approachSettlement.MarketID;
                    czManager.OnApproachSettlement(approachSettlement.Name);
                    settlementActivity.OnApproachSettlement(approachSettlement);
                    break;
                case DataScannedEvent.DataScannedEventArgs scannedData:
                    if (currentSystem is null || string.IsNullOrEmpty(currentSuperCruiseDestination))
                        break;

                    if (string.Equals(scannedData.Type, "$Datascan_ShipUplink;") && scannedData.Timestamp >= lastThursday)
                    {
                        var known = megaShipScans.FirstOrDefault(x => string.Equals(x.MegaShipName, currentSuperCruiseDestination)
                                                    && x.SystemAddress == currentSystem.Address);

                        if (known != null)
                        {
                            break;
                        }

                        var megaship = new MegaShipScan(scannedData.Timestamp, currentSystem.Name, currentSystem.Address, currentSuperCruiseDestination);
                        megaShipScans.Add(megaship);

                        if (IsLive)
                            MegaShipScansUpdated?.Invoke(this, EventArgs.Empty);
                    }
                    break;
                case DiedEvent.DiedEventArgs died:
                    czManager.Reset();
                    settlementActivity.Reset();
                    break;

            }
        }

        private string GetVictimFaction(CommitCrimeEvent.CommitCrimeEventArgs e)
        {
            if (string.Equals(e.CrimeType, "onFoot_murder"))
                return e.Faction ?? string.Empty;

            if (!string.IsNullOrEmpty(e.Victim) && shipTargets.TryGetValue(e.Victim, out var value))
                return value;

            return e.Faction ?? string.Empty;
        }

        private void CheckForCZ(DateTime timestamp)
        {
            if (currentSystem == null)
                return;

            if (czManager.HasConflict())
            {
                currentSystem.AddWar(czManager.GetConflictZone(timestamp));
                UpdateSystemIfLive(currentSystem);
                return;
            }
            czManager.Reset();
        }
    }
}
