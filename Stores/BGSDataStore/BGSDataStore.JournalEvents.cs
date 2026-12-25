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
                case FileheaderEvent.FileheaderEventArgs: HandleFileheader(); break;
                case LoadGameEvent.LoadGameEventArgs load: HandleLoadGame(load); break;
                case LocationEvent.LocationEventArgs location: HandleLocation(location); break;
                case FSDJumpEvent.FSDJumpEventArgs fsdJump: HandleFSDJump(fsdJump); break;
                case CarrierJumpEvent.CarrierJumpEventArgs carrierJump: HandleCarrierJump(carrierJump); break;
                case MissionAcceptedEvent.MissionAcceptedEventArgs accepted: HandleMissionAccepted(accepted); break;
                case MissionRedirectedEvent.MissionRedirectedEventArgs redirected: HandleMissionRedirected(redirected); break;
                case MissionCompletedEvent.MissionCompletedEventArgs completed: HandleMissionCompleted(completed); break;
                case MissionFailedEvent.MissionFailedEventArgs missionFailed: HandleMissionFailed(missionFailed); break;
                case MissionAbandonedEvent.MissionAbandonedEventArgs abandoned: HandleMissionAbandoned(abandoned); break;
                case MissionsEvent.MissionsEventArgs missionsEvt: HandleMissions(missionsEvt); break;
                case DockedEvent.DockedEventArgs docked: HandleDocked(docked); break;
                case UndockedEvent.UndockedEventArgs: HandleUndocked(); break;
                case FactionKillBondEvent.FactionKillBondEventArgs factionKillBond: HandleFactionKillBond(factionKillBond); break;
                case RedeemVoucherEvent.RedeemVoucherEventArgs redeemVoucher: HandleRedeemVoucher(redeemVoucher); break;
                case MarketBuyEvent.MarketBuyEventArgs marketBuy: HandleMarketBuy(marketBuy); break;
                case MarketSellEvent.MarketSellEventArgs marketSell: HandleMarketSell(marketSell); break;
                case CommitCrimeEvent.CommitCrimeEventArgs commitCrime: HandleCommitCrime(commitCrime); break;
                case SellExplorationDataEvent.SellExplorationDataEventArgs sellData: HandleSellExplorationData(sellData); break;
                case MultiSellExplorationDataEvent.MultiSellExplorationDataEventArgs m_sellData: HandleMultiSellExplorationData(m_sellData); break;
                case SearchAndRescueEvent.SearchAndRescueEventArgs searchAndRescueData: HandleSearchAndRescue(searchAndRescueData); break;
                case SupercruiseDestinationDropEvent.SupercruiseDestinationDropEventArgs scDestDrop: HandleSupercruiseDestinationDrop(scDestDrop); break;
                case SupercruiseEntryEvent.SupercruiseEntryEventArgs scEntry: HandleSupercruiseEntry(scEntry); break;
                case ShipTargetedEvent.ShipTargetedEventArgs shipTargetedData: HandleShipTargeted(shipTargetedData); break;
                case MusicEvent.MusicEventArgs music: HandleMusic(music); break;
                case ShutdownEvent.ShutdownEventArgs shutdown: HandleShutdown(shutdown); break;
                case ApproachSettlementEvent.ApproachSettlementEventArgs approachSettlement: HandleApproachSettlement(approachSettlement); break;
                case DataScannedEvent.DataScannedEventArgs scannedData: HandleDataScanned(scannedData); break;
                case DiedEvent.DiedEventArgs: HandleDied(); break;
            }
        }

        private void HandleFileheader()
        {
            //CheckForCZ(file.Timestamp);
            czManager.Reset();
        }

        private void HandleLoadGame(LoadGameEvent.LoadGameEventArgs load)
        {
            odyssey = load.Odyssey;
            settlementActivity.Reset();
            //czManager.Reset();
            CheckForCZ(load.Timestamp);
            if (IsLive)
                UpdatePreviousThursday();
        }

        private void HandleLocation(LocationEvent.LocationEventArgs location)
        {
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
                return;
            }

            var system = new BGSStarSystem(location);
            TryAddSystem(system, location.Timestamp);

            if (string.IsNullOrEmpty(location.StationName)
                || string.IsNullOrEmpty(location.StationFaction?.Name)
                || !sharedData.Factions.TryGetValue(location.StationFaction.Name, out var faction))
            {
                return;
            }

            currentStation = new Station(location, faction, system);
        }

        private void HandleFSDJump(FSDJumpEvent.FSDJumpEventArgs fsdJump)
        {
            shipTargets.Clear();
            settlementActivity.Reset();
            CurrentSystemAddress = fsdJump.SystemAddress;
            CurrentSystemName = fsdJump.StarSystem;
            CheckForCZ(fsdJump.Timestamp);
            //Ignore systems with less than 2 factions
            if (fsdJump.Factions is null || fsdJump.Factions.Count < 2)
            {
                currentSystem = null;
                return;
            }
            var nSystem = new BGSStarSystem(fsdJump);

            TryAddSystem(nSystem, fsdJump.Timestamp);
        }

        private void HandleCarrierJump(CarrierJumpEvent.CarrierJumpEventArgs carrierJump)
        {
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
                return;
            }

            var cSystem = new BGSStarSystem(carrierJump);
            TryAddSystem(cSystem, carrierJump.Timestamp);

            if (string.IsNullOrEmpty(carrierJump.StationName)
                 || string.IsNullOrEmpty(carrierJump.StationFaction?.Name)
                || !sharedData.Factions.TryGetValue(carrierJump.StationFaction.Name, out var fctn))
            {
                return;
            }

            currentStation = new Station(carrierJump, fctn, cSystem);
        }

        private void HandleMissionAccepted(MissionAcceptedEvent.MissionAcceptedEventArgs accepted)
        {
            if (string.IsNullOrEmpty(CurrentStationName))
            {
                return;
            }

            var mission = new BGSMission(accepted,
                                              CurrentSystemAddress,
                                              CurrentSystemName,
                                              CurrentMarketID,
                                              CurrentStationName,
                                              odyssey);

            missions.Add(mission);
            UpdateMissionIfLive(mission);
        }

        private void HandleMissionRedirected(MissionRedirectedEvent.MissionRedirectedEventArgs redirected)
        {
            var rMission = missions.FirstOrDefault(x => x.MissionID == redirected.MissionID);
            if (rMission != null)
            {
                rMission.CurrentState = MissionState.Redirected;
                UpdateMissionIfLive(rMission);
            }
        }

        private void HandleMissionCompleted(MissionCompletedEvent.MissionCompletedEventArgs completed)
        {
            var cMission = missions.FirstOrDefault(x => x.MissionID == completed.MissionID);
            if (cMission != null)
            {
                cMission.CurrentState = MissionState.Completed;
                cMission.CompletionTime = completed.Timestamp;
                cMission.Reward = completed.Reward == 0 ? -completed.Donated : completed.Reward;
                cMission.ApplyFactionEffects(completed.FactionEffects);

                foreach (var address in cMission.InfluencedSystems)
                    AddMissionTick(address, completed.Timestamp);

                UpdateMissionIfLive(cMission);
            }
        }

        private void HandleMissionFailed(MissionFailedEvent.MissionFailedEventArgs missionFailed)
        {
            var fMission = missions.FirstOrDefault(x => x.MissionID == missionFailed.MissionID);
            if (fMission != null)
            {
                fMission.CurrentState = MissionState.Failed;
                fMission.CompletionTime = missionFailed.Timestamp;
                fMission.Reward = 0;
                AddMissionTick(fMission.OriginSystemAddress, missionFailed.Timestamp);
                UpdateMissionIfLive(fMission);
            }
        }

        /// <summary>
        /// Lists the system in the tick a mission changed it in, as we can be somewhere else at the time.
        /// Missions that ran out while the game was closed fail at the next login, wherever that is.
        /// </summary>
        private void AddMissionTick(ulong systemAddress, DateTime eventTime)
        {
            if (systems.TryGetValue(systemAddress, out var system))
                system.AddMissionTick(eventTime);
        }

        private void HandleMissionAbandoned(MissionAbandonedEvent.MissionAbandonedEventArgs abandoned)
        {
            var aMission = missions.FirstOrDefault(x => x.MissionID == abandoned.MissionID);
            if (aMission != null)
            {
                aMission.CurrentState = MissionState.Abandoned;
                aMission.CompletionTime = abandoned.Timestamp;
                aMission.Reward = 0;
                UpdateMissionIfLive(aMission);
            }
        }

        private void HandleMissions(MissionsEvent.MissionsEventArgs missionsEvt)
        {
            //The list is often empty aboard someone else's ship. The full one is sent again in our own
            if (crew.AboardOtherShip)
                return;
            //Check if we've started an operation and shouldn't check for missions to be removed
            if (missionsEvt.Active.Count == 1 && missionsEvt.Failed.Count == 0 && missionsEvt.Complete.Count == 0
                && missionsEvt.Active[0].Expires == 0)
            {
                return;
            }
            //check failed
            foreach (var failed in missionsEvt.Failed)
            {
                var failMission = missions.FirstOrDefault(x => x.MissionID == failed.MissionID);
                //The same ones can be listed at every login, so don't move a failure we already know of to a later tick
                if (failMission != null && failMission.CurrentState <= MissionState.Redirected)
                {
                    failMission.CurrentState = MissionState.Failed;
                    failMission.CompletionTime = missionsEvt.Timestamp;
                    failMission.Reward = 0;
                    AddMissionTick(failMission.OriginSystemAddress, missionsEvt.Timestamp);
                }
            }

            var missionsToRemove = missions.Where(x => x.CurrentState <= MissionState.Redirected).ToList();

            if (missionsToRemove.Count == 0)
                return;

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
        }

        private void HandleDocked(DockedEvent.DockedEventArgs docked)
        {
            if (!docked.HasStationDetails())
                return;
            CurrentStationName = string.IsNullOrEmpty(docked.StationName_Localised) ? docked.StationName : docked.StationName_Localised;
            CurrentSystemAddress = docked.SystemAddress;
            CurrentSystemName = docked.StarSystem;
            CurrentMarketID = docked.MarketID;
            CheckForNewTick();

            if (string.IsNullOrEmpty(docked.StationName)
                 || string.IsNullOrEmpty(docked.StationFaction?.Name)
                || !sharedData.Factions.TryGetValue(docked.StationFaction.Name, out var statinFaction))
            {
                return;
            }
            if (currentSystem != null)
            {
                currentStation = new Station(docked, statinFaction, currentSystem, CurrentStationName);
                UpdateStationIfLive(currentStation);
            }
        }

        private void HandleUndocked()
        {
            CurrentStationName = string.Empty;
            CurrentMarketID = 0;
            currentStation = null;
            UpdateStationIfLive(currentStation);
        }

        private void HandleFactionKillBond(FactionKillBondEvent.FactionKillBondEventArgs factionKillBond)
        {
            czManager.OnEarnedBonds(factionKillBond.Reward, factionKillBond.AwardingFaction);
            settlementActivity.OnFactionKillBond(factionKillBond);
        }

        private void HandleRedeemVoucher(RedeemVoucherEvent.RedeemVoucherEventArgs redeemVoucher)
        {
            if (currentSystem == null)
                return;
            if (redeemVoucher.Factions == null || redeemVoucher.Factions.Count == 0)
            {
                if (string.IsNullOrEmpty(redeemVoucher.Faction))
                    return;

                currentSystem
                    .VoucherClaims
                    .Add(new VoucherClaim(redeemVoucher.Type, redeemVoucher.Faction, redeemVoucher.Amount, redeemVoucher.Timestamp));

                if (IsLive)
                    VouchersClaimedEvent?.Invoke(this, currentSystem);
                return;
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
        }

        private void HandleMarketBuy(MarketBuyEvent.MarketBuyEventArgs marketBuy)
        {
            if (currentSystem == null || currentStation == null || currentStation.MarketID != marketBuy.MarketID)
                return;

            currentSystem.Transactions.Add(new(marketBuy, currentStation.StationFaction));
            UpdateSystemIfLive(currentSystem);
        }

        private void HandleMarketSell(MarketSellEvent.MarketSellEventArgs marketSell)
        {
            if (currentSystem == null || currentStation == null || currentStation.MarketID != marketSell.MarketID)
                return;

            currentSystem.Transactions.Add(new(marketSell, currentStation.StationFaction));
            UpdateSystemIfLive(currentSystem);
        }

        private void HandleCommitCrime(CommitCrimeEvent.CommitCrimeEventArgs commitCrime)
        {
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
        }

        private void HandleSellExplorationData(SellExplorationDataEvent.SellExplorationDataEventArgs sellData)
        {
            if (currentSystem == null || currentStation == null)
                return;

            if (sharedData.Factions.TryGetValue(currentStation.StationFaction.Name, out var fct))
            {

                currentSystem.CartoData.Add(new(sellData, fct));
                UpdateSystemIfLive(currentSystem);
            }
        }

        private void HandleMultiSellExplorationData(MultiSellExplorationDataEvent.MultiSellExplorationDataEventArgs m_sellData)
        {
            if (currentSystem == null || currentStation == null)
                return;

            if (sharedData.Factions.TryGetValue(currentStation.StationFaction.Name, out var factn))
            {

                currentSystem.CartoData.Add(new(m_sellData, factn));
                UpdateSystemIfLive(currentSystem);
            }
        }

        private void HandleSearchAndRescue(SearchAndRescueEvent.SearchAndRescueEventArgs searchAndRescueData)
        {
            if (currentSystem == null || currentStation == null || currentStation.MarketID != searchAndRescueData.MarketID)
                return;

            if (sharedData.Factions.TryGetValue(currentStation.StationFaction.Name, out var _factn))
            {
                currentSystem.SearchAndRescueData.Add(new(searchAndRescueData, _factn));
                UpdateSystemIfLive(currentSystem);
            }
        }

        private void HandleSupercruiseDestinationDrop(SupercruiseDestinationDropEvent.SupercruiseDestinationDropEventArgs scDestDrop)
        {
            currentSuperCruiseDestination = scDestDrop.Type;
            shipTargets.Clear();
            czManager.OnDestinationDrop(scDestDrop.Type);
        }

        private void HandleSupercruiseEntry(SupercruiseEntryEvent.SupercruiseEntryEventArgs scEntry)
        {
            CurrentStationName = string.Empty;
            CurrentMarketID = 0;
            currentStation = null;
            UpdateStationIfLive(currentStation);
            currentSuperCruiseDestination = null;
            shipTargets.Clear();
            settlementActivity.Reset();
            CheckForCZ(scEntry.Timestamp);
        }

        private void HandleShipTargeted(ShipTargetedEvent.ShipTargetedEventArgs shipTargetedData)
        {
            if (string.IsNullOrEmpty(shipTargetedData.Faction))
                return;

            var name = shipTargetedData.PilotName_Localised ?? shipTargetedData.PilotName;

            if (shipTargets.ContainsKey(name))
            {
                shipTargets[name] = shipTargetedData.Faction;
                return;
            }
            shipTargets.TryAdd(shipTargetedData.PilotName_Localised ?? shipTargetedData.PilotName, shipTargetedData.Faction);
        }

        private void HandleMusic(MusicEvent.MusicEventArgs music)
        {
            if (string.Equals(music.MusicTrack, "MainMenu") == false)
            {
                return;
            }
            CheckForCZ(music.Timestamp);
            currentSystem = null;
            CurrentSystemAddress = 0;
            CurrentSystemName = string.Empty;
            CurrentStationName = string.Empty;
            currentStation = null;
        }

        private void HandleShutdown(ShutdownEvent.ShutdownEventArgs shutdown)
        {
            CheckForCZ(shutdown.Timestamp);
            currentSystem = null;
            CurrentSystemAddress = 0;
            CurrentSystemName = string.Empty;
            CurrentStationName = string.Empty;
            currentStation = null;
        }

        private void HandleApproachSettlement(ApproachSettlementEvent.ApproachSettlementEventArgs approachSettlement)
        {
            CurrentStationName = approachSettlement.Name;
            CurrentSystemAddress = approachSettlement.SystemAddress;
            CurrentMarketID = approachSettlement.MarketID;
            czManager.OnApproachSettlement(approachSettlement.Name);
            settlementActivity.OnApproachSettlement(approachSettlement);
        }

        private void HandleDataScanned(DataScannedEvent.DataScannedEventArgs scannedData)
        {
            if (currentSystem is null || string.IsNullOrEmpty(currentSuperCruiseDestination))
                return;

            if (string.Equals(scannedData.Type, "$Datascan_ShipUplink;") && scannedData.Timestamp >= lastThursday)
            {
                var known = megaShipScans.FirstOrDefault(x => string.Equals(x.MegaShipName, currentSuperCruiseDestination)
                                            && x.SystemAddress == currentSystem.Address);

                if (known != null)
                {
                    return;
                }

                var megaship = new MegaShipScan(scannedData.Timestamp, currentSystem.Name, currentSystem.Address, currentSuperCruiseDestination);
                megaShipScans.Add(megaship);

                if (IsLive)
                    MegaShipScansUpdated?.Invoke(this, EventArgs.Empty);
            }
        }

        private void HandleDied()
        {
            czManager.Reset();
            settlementActivity.Reset();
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
