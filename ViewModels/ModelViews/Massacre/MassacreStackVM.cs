using ODEliteTracker.Models.Missions;
using ODEliteTracker.Models.Settings;
using ODMVVM.Extensions;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;

namespace ODEliteTracker.ViewModels.ModelViews.Massacre
{
    public sealed class MassacreStackVM : ODObservableObject
    {
        public MassacreStackVM(string issuingFaction, string targetFaction, string starSystem, string targetSystem, MissionBoostSettings boost)
        {
            this.boost = boost;
            boostChanged = OnBoostChanged;
            this.boost.Subscribe(boostChanged);
            IssuingFaction = issuingFaction;
            TargetFaction = targetFaction;
            TargetSystem = targetSystem;

            if (StarSystem.Contains(starSystem) == false)
            {
                StarSystem.Add(starSystem);
            }
        }

        public string IssuingFaction { get; }
        public string TargetFaction { get; }
        public string TargetSystem { get; }
        public List<string> StarSystem { get; } = [];
        private readonly MissionBoostSettings boost;
        //Held here so the boost settings only keep a weak reference to this view model
        private readonly EventHandler boostChanged;
        public int Reward => ActiveMissions.Sum(x => x.DisplayReward);
        public int Kills => ActiveMissions.Sum(x => x.KillCount);
        public int ActiveKills => ActiveMissions.Where(x => x.CurrentState == MissionState.Active).Sum(x => x.Kills);
        public int KillsRemaining => ActiveMissions.Sum(x => x.KillCount - x.Kills);

        private int killDifference;
        public int KillDifference
        {
            get => killDifference;
            set
            {
                killDifference = value;
                OnPropertyChanged(nameof(KillDifference));
            }
        }

        public string RewardString => $"{Reward:N0}";
        public int ActiveMissionCount => Missions.Count(x => x.CurrentState < MissionState.Completed);
        public ObservableCollection<MassacreMissionVM> Missions { get; } = [];
        public IEnumerable<MassacreMissionVM> ActiveMissions => Missions.Where(x => x.CurrentState < MissionState.Completed);

        private bool highlight;
        public bool Highlight
        {
            get => highlight;
            set
            {
                highlight = value;
                OnPropertyChanged(nameof(Highlight));
            }
        }

        private void OnBoostChanged(object? sender, EventArgs e)
        {
            OnPropertyChanged(nameof(Reward));
            OnPropertyChanged(nameof(RewardString));
        }

        public MassacreMissionVM? AddMission(MassacreMission mission)
        {
            var newMission = Missions.FirstOrDefault(x => x.MissionID == mission.MissionID);

            if (newMission != null)
                return null;

            newMission = new(mission, boost);

            if (StarSystem.Contains(mission.OriginSystemName) == false)
                StarSystem.Add(mission.OriginSystemName);

            Missions.AddItem(newMission);
            OnPropertyChanged(nameof(Reward));
            OnPropertyChanged(nameof(RewardString));
            OnPropertyChanged(nameof(Kills));
            OnPropertyChanged(nameof(KillsRemaining));
            OnPropertyChanged(nameof(StarSystem));
            OnPropertyChanged(nameof(ActiveMissions));

            return newMission;
        }

        public void UpdateMission(MassacreMission mission)
        {
            //Nothing to do if the mission is still active
            if (mission.CurrentState < MissionState.Completed)
                return;

            var known = Missions.FirstOrDefault(x => x.MissionID == mission.MissionID);

            if (known == null)
                return;

            OnPropertyChanged(nameof(ActiveMissionCount));
            OnPropertyChanged(nameof(RewardString));
            OnPropertyChanged(nameof(Kills));
            OnPropertyChanged(nameof(ActiveMissions));
            OnPropertyChanged(nameof(KillsRemaining));
        }

        internal void UpdateKills()
        {
            OnPropertyChanged(nameof(KillsRemaining));
        }
    }
}