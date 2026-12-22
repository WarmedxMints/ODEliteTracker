using ODEliteTracker.Models.Missions;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Stores;
using ODMVVM.Events;
using ODMVVM.Extensions;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;

namespace ODEliteTracker.ViewModels.ModelViews.Massacre
{
    /// <summary>
    /// Builds the massacre mission stacks. Shared by the massacre view and overlay
    /// </summary>
    public sealed class MassacreStacksContainer : ODObservableObject, ISharedInstance
    {
        private readonly MassacreMissionStore massacreStore;
        private readonly List<MassacreStackVM> stacks = [];
        private readonly MissionBoostSettings boost;

        public MassacreStacksContainer(MassacreMissionStore massacreStore, SettingsStore settings)
        {
            this.massacreStore = massacreStore;
            boost = settings.MissionBoostSettings;

            this.massacreStore.StoreLive += OnStoreLive;
            this.massacreStore.MissionAddedEvent += OnMissionAdded;
            this.massacreStore.MissionUpdatedEvent += OnMissionUpdated;
            this.massacreStore.MissionsUpdatedEvent += OnMissionsUpdated;

            if (this.massacreStore.IsLive)
                OnStoreLive(this.massacreStore, true);
        }

        public void Dispose()
        {
            massacreStore.StoreLive -= OnStoreLive;
            massacreStore.MissionAddedEvent -= OnMissionAdded;
            massacreStore.MissionUpdatedEvent -= OnMissionUpdated;
            massacreStore.MissionsUpdatedEvent -= OnMissionsUpdated;
        }

        public bool SharedIsLive => massacreStore.IsLive;
        public ODEventHandler<bool> SharedInstanceLive { get; } = new();

        /// <summary>
        /// Fired after any change to the stacks or their missions
        /// </summary>
        public ODEventHandler StacksUpdated { get; } = new();

        public IReadOnlyList<MassacreStackVM> Stacks => stacks;
        public ObservableCollection<FactionStackVM> FactionStacks { get; } = [];

        private void OnStoreLive(object? sender, bool e)
        {
            if (e)
                BuildStacks();

            SharedInstanceLive.Invoke(this, e);
        }

        private void OnMissionsUpdated(object? sender, EventArgs e)
        {
            BuildStacks();
        }

        private void BuildStacks()
        {
            stacks.Clear();
            FactionStacks.ClearCollection();

            foreach (var mission in massacreStore.Missions)
            {
                AddMissionToStack(mission);
            }

            var factionMissions = stacks.Where(x => x.ActiveMissionCount > 0)
                                        .SelectMany(x => x.Missions)
                                        .Where(x => x.CurrentState <= MissionState.Completed)
                                        .GroupBy(x => new { x.TargetFaction, x.TargetSystem });

            FactionStacks.AddRange(factionMissions.Select(x => new FactionStackVM(x.Key.TargetFaction, x.Key.TargetSystem, [.. x], boost)));

            UpdateKillDifferences();
            StacksUpdated.Invoke(this, EventArgs.Empty);
        }

        private void OnMissionAdded(object? sender, MassacreMission e)
        {
            var mission = AddMissionToStack(e);

            if (mission is null)
                return;

            var knownFactionStack = FindFactionStack(e);

            if (knownFactionStack != null)
                knownFactionStack.AddMission(mission);
            else
                FactionStacks.AddItem(new(e.TargetFaction, e.TargetSystem, [mission], boost));

            UpdateKillDifferences();
            StacksUpdated.Invoke(this, EventArgs.Empty);
        }

        private void OnMissionUpdated(object? sender, MassacreMission e)
        {
            var stack = stacks.FirstOrDefault(x => x.Missions.Any(m => m.MissionID == e.MissionID));

            if (stack == null)
                return;

            var mission = stack.Missions.First(x => x.MissionID == e.MissionID);
            mission.Update(e);
            stack.UpdateKills();

            if (e.CurrentState >= MissionState.Completed)
            {
                //Stacks with no active missions are kept, the view hides them but still lists their completed missions
                stack.UpdateMission(e);
                UpdateKillDifferences();
            }

            var factionStack = FindFactionStack(e);

            if (factionStack != null && factionStack.Update(mission) && factionStack.CurrentMissionCount == 0)
            {
                FactionStacks.RemoveItem(factionStack);
            }

            StacksUpdated.Invoke(this, EventArgs.Empty);
        }

        //The same faction can be a target in more than one system
        private FactionStackVM? FindFactionStack(MassacreMission mission)
        {
            return FactionStacks.FirstOrDefault(x => string.Equals(x.TargetFaction, mission.TargetFaction)
                                                && string.Equals(x.TargetSystem, mission.TargetSystem));
        }

        private MassacreMissionVM? AddMissionToStack(MassacreMission mission)
        {
            var stack = stacks.FirstOrDefault(x => string.Equals(x.IssuingFaction, mission.IssuingFaction)
                                                && string.Equals(x.TargetFaction, mission.TargetFaction)
                                                && string.Equals(x.TargetSystem, mission.TargetSystem));

            if (stack is null)
            {
                stack = new MassacreStackVM(mission.IssuingFaction, mission.TargetFaction, mission.OriginSystemName, mission.TargetSystem, boost);
                stacks.Add(stack);
            }
            return stack.AddMission(mission);
        }

        private void UpdateKillDifferences()
        {
            foreach (var target in stacks.GroupBy(x => new { x.TargetFaction, x.TargetSystem }))
            {
                var maxKills = target.Max(x => x.Kills);

                foreach (var stack in target)
                {
                    stack.KillDifference = maxKills - stack.Kills;
                }
            }
        }
    }
}
