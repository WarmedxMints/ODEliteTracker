using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Helpers;
using ODEliteTracker.Models.Missions;
using ODEliteTracker.Services;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;

namespace ODEliteTracker.Stores
{
    public sealed class MassacreMissionStore : LogProcessorBase
    {
        public MassacreMissionStore(IManageJournalEvents journalManager)
        {
            this.journalManager = journalManager;
            this.journalManager.RegisterLogProcessor(this);
        }

        private IManageJournalEvents journalManager;
        private readonly List<MassacreMission> missions = [];

        private ulong CurrentSystemAddress;
        private string CurrentSystemName = "Unknown";
        private ulong CurrentMarketID;
        private string CurrentStationName = "Unknown";
        private bool odyssey;
        public override string StoreName => "Massacre Mission";
        public List<MassacreMission> Missions { get { return missions; } }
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
                { JournalTypeEnum.MissionAbandoned, true},
                { JournalTypeEnum.MissionAccepted, true},
                { JournalTypeEnum.MissionCompleted, true},
                { JournalTypeEnum.MissionFailed, true},
                { JournalTypeEnum.MissionRedirected, true},
                { JournalTypeEnum.Missions, true},
                { JournalTypeEnum.Bounty, true},
                { JournalTypeEnum.Docked, true},
                { JournalTypeEnum.Undocked, true},
                { JournalTypeEnum.GameModeChange, true},
            };
        }

        public ODEventHandler<MassacreMission> MissionAddedEvent = new();
        public ODEventHandler<MassacreMission> MissionUpdatedEvent = new();
        public ODEventHandler MissionsUpdatedEvent = new();
        private bool inMainGame;

        private readonly CrewTracker crew = new();

        public override void ParseJournalEvent(JournalEntry evt)
        {
            if (EventsToParse.ContainsKey(evt.EventType) == false)
                return;

            crew.Update(evt);

            switch (evt.EventData)
            {
                case GameModeChangeEvent.GameModeChangeEventArgs mode:
                    inMainGame = string.Equals(mode.GameMode, "MainGame");
                    break;
                case LoadGameEvent.LoadGameEventArgs load:
                    odyssey = load.Odyssey;
                    break;
                case LocationEvent.LocationEventArgs location:
                    CurrentSystemAddress = location.SystemAddress;
                    CurrentSystemName = location.StarSystem;

                    if (string.IsNullOrEmpty(location.StationName) == false)
                    {
                        CurrentStationName = location.StationName;
                        CurrentMarketID = location.MarketID;
                    }
                    break;
                case FSDJumpEvent.FSDJumpEventArgs fsdJump:
                    CurrentSystemAddress = fsdJump.SystemAddress;
                    CurrentSystemName = fsdJump.StarSystem;
                    break;
                case MissionAcceptedEvent.MissionAcceptedEventArgs accepted:
                    if (string.IsNullOrEmpty(CurrentStationName)
                       || accepted.KillCount is null
                       || accepted.KillCount == 0
                       || string.IsNullOrEmpty(accepted.TargetFaction)
                       || accepted.TargetType == null
                       || !accepted.TargetType.Contains("MissionUtil_FactionTag_Pirate", StringComparison.OrdinalIgnoreCase))
                    {
                        break;
                    }

                    var mission = new MassacreMission(accepted,
                                                      CurrentSystemAddress,
                                                      CurrentSystemName,
                                                      CurrentMarketID,
                                                      CurrentStationName,
                                                      odyssey);

                    missions.Add(mission);
                    if (IsLive)
                        MissionAddedEvent?.Invoke(this, mission);
                    break;
                case MissionRedirectedEvent.MissionRedirectedEventArgs redirected:
                    var rMission = missions.FirstOrDefault(x => x.MissionID == redirected.MissionID);
                    if (rMission != null)
                    {
                        rMission.CurrentState = MissionState.Redirected;
                        rMission.Kills = rMission.KillCount;
                        if
                            (IsLive)
                            MissionUpdatedEvent?.Invoke(this, rMission);
                    }
                    break;
                case MissionCompletedEvent.MissionCompletedEventArgs completed:
                    var cMission = missions.FirstOrDefault(x => x.MissionID == completed.MissionID);
                    if (cMission != null)
                    {
                        cMission.CurrentState = MissionState.Completed;
                        cMission.CompletionTime = completed.Timestamp;
                        cMission.Reward = completed.Reward;
                        cMission.Kills = cMission.KillCount;
                        if (IsLive)
                            MissionUpdatedEvent?.Invoke(this, cMission);
                    }
                    break;
                case MissionFailedEvent.MissionFailedEventArgs missionFailed:
                    var fMission = missions.FirstOrDefault(x => x.MissionID == missionFailed.MissionID);
                    if (fMission != null)
                    {
                        fMission.CurrentState = MissionState.Failed;
                        fMission.Reward = 0;
                        if (IsLive)
                            MissionUpdatedEvent?.Invoke(this, fMission);
                    }
                    break;
                case MissionAbandonedEvent.MissionAbandonedEventArgs abandoned:
                    var aMission = missions.FirstOrDefault(x => x.MissionID == abandoned.MissionID);
                    if (aMission != null)
                    {
                        aMission.CurrentState = MissionState.Abandoned;
                        aMission.Reward = 0;
                        if (IsLive)
                            MissionUpdatedEvent?.Invoke(this, aMission);
                    }
                    break;
                case MissionsEvent.MissionsEventArgs missionsEvt:
                    //The list is often empty aboard someone else's ship. The full one is sent again in our own
                    if (crew.AboardOtherShip)
                        break;
                    //Check if we are in an operation
                    if (inMainGame == false)
                    {
                        break;
                    }
                    //Before GameModeChange was added, a single active mission with no expiry was the only sign of an operation
                    if (missionsEvt.Active.Count == 1 && missionsEvt.Failed.Count == 0 && missionsEvt.Complete.Count == 0
                        && missionsEvt.Active[0].Expires == 0)
                    {
                        break;
                    }
                    var evtMissions = new List<Mission>();

                    evtMissions.AddRange(missionsEvt.Active);
                    evtMissions.AddRange(missionsEvt.Complete);
                    evtMissions.AddRange(missionsEvt.Failed);

                    //An empty list is still the game's full list, so any mission still held has expired
                    var missionsToRemove = new List<MassacreMission>();

                    foreach (var m in missions)
                    {
                        if (m.CurrentState == MissionState.Completed || m.Odyssey != odyssey)
                            continue;

                        var mis = evtMissions.FirstOrDefault(x => x.MissionID == m.MissionID);

                        if (mis is null)
                        {
                            missionsToRemove.Add(m);
                        }
                    }

                    if (missionsToRemove.Count == 0)
                        break;

                    foreach (var ms in missionsToRemove)
                    {
                        missions.Remove(ms);
                    }
                    if (IsLive)
                        MissionsUpdatedEvent?.Invoke(this, EventArgs.Empty);
                    break;
                case BountyEvent.BountyEventArgs bountyEvt:
                    //Check if we are in an operation
                    if (inMainGame == false)
                    {
                        break;
                    }
                    if (bountyEvt.VictimFaction.Contains("faction_none")
                       || bountyEvt.VictimFaction.Contains("faction_Pirate")
                       || bountyEvt.Target.Contains("suit")
                       || bountyEvt.TotalReward <= 0)
                    {
                        break;
                    }
                    var factionMissions = missions.Where(x => string.Equals(x.TargetFaction, bountyEvt.VictimFaction)).GroupBy(x => x.IssuingFaction);

                    foreach (var factionMission in factionMissions)
                    {
                        var activeMission = factionMission.FirstOrDefault(x => x.CurrentState == MissionState.Active);

                        if (activeMission != default)
                        {
                            activeMission.Kills++;
                            if (IsLive)
                                MissionUpdatedEvent?.Invoke(this, activeMission);
                        }
                    }
                    break;
                case DockedEvent.DockedEventArgs docked:
                    if (!docked.HasStationDetails())
                        break;
                    CurrentStationName = string.IsNullOrEmpty(docked.StationName_Localised) ? docked.StationName : docked.StationName_Localised;
                    CurrentSystemAddress = docked.SystemAddress;
                    CurrentSystemName = docked.StarSystem;
                    CurrentMarketID = docked.MarketID;
                    break;
                case UndockedEvent.UndockedEventArgs undocked:
                    CurrentStationName = string.Empty;
                    CurrentMarketID = 0;
                    break;

            }
        }
        public override void ClearData()
        {
            crew.Reset();
            missions.Clear();
            IsLive = false;
        }

        public override void Dispose()
        {
            this.journalManager.UnregisterLogProcessor(this);
        }
    }
}