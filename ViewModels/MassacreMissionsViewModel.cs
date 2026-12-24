using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Missions;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Massacre;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;

namespace ODEliteTracker.ViewModels
{
    public sealed class MassacreMissionsViewModel : ODViewModel
    {
        public override string ToString()
        {
            return Loc.Get("Massacre Mission Tracker");
        }

        public MassacreMissionsViewModel(MassacreMissionStore massacreStore,
                                         SharedDataStore sharedData,
                                         SettingsStore settings,
                                         ISharedInstancePool pool)
        {
            this.massacreStore = massacreStore;
            this.sharedDataStore = sharedData;
            this.settings = settings;

            //Leased before subscribing to the store so the stacks are built when we are told it is live
            stacksLease = pool.Acquire<MassacreStacksContainer>();
            StacksContainer.StacksUpdated.Subscribe(OnStacksUpdated);
            this.massacreStore.StoreLive += OnStoreLive;

            this.sharedDataStore.CurrentBody_StationChanged += OnCurrentStationChanged;
            //Timer to update expiry time every minute
            expiryTimeUpdateTimer = new Timer(OnUpdateExpiry, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

            if (this.massacreStore.IsLive)
            {
                OnStoreLive(null, true);
            }
        }

        private void OnCurrentStationChanged(object? sender, string? e)
        {
            foreach (var mission in activeMissions)
            {
                mission.UpdateStation(sharedDataStore.CurrentMarketID);
            }
        }

        public override bool IsLive { get => massacreStore.IsLive; }

        /// <summary>
        /// The squadron boost settings, shared with the mission lists and the boost button
        /// </summary>
        public MissionBoostSettings MissionBoost => settings.MissionBoostSettings;
        public override void Dispose()
        {
            massacreStore.StoreLive -= OnStoreLive;
            StacksContainer.StacksUpdated.Unsubscribe(OnStacksUpdated);
            sharedDataStore.CurrentBody_StationChanged -= OnCurrentStationChanged;
            expiryTimeUpdateTimer.Dispose();

            //The overlay can keep the stacks alive, so don't leave anything highlighted from a mouse over
            foreach (var stack in StacksContainer.Stacks)
            {
                stack.Highlight = false;
                foreach (var mission in stack.Missions)
                    mission.Highlight = false;
            }
            stacksLease.Dispose();
        }

        private readonly MassacreMissionStore massacreStore;
        private readonly SharedDataStore sharedDataStore;
        private readonly SettingsStore settings;
        private readonly Timer expiryTimeUpdateTimer;
        private readonly InstanceLease<MassacreStacksContainer> stacksLease;
        private MassacreStacksContainer StacksContainer => stacksLease.Instance;

        public MassacreStackSorting StackSorting
        {
            get => settings.MassacreSettings.StackSorting;
            set
            {
                settings.MassacreSettings.StackSorting = value;
                OnPropertyChanged(nameof(StackSorting));
                OnPropertyChanged(nameof(Stacks));
            }
        }

        public GridSize ActiveMissionsGridSize => settings.MassacreSettings.ActiveMissionsGridSize;

        public IEnumerable<MassacreStackVM> Stacks
        {
            get
            {
                var stacks = StacksContainer.Stacks;
                var massacreStacks = HideCompletedStacks ? stacks.Where(x => x.ActiveMissionCount > 0 && x.KillsRemaining > 0)
                    : stacks.Where(x => x.ActiveMissionCount > 0);

                return StackSorting switch
                {
                    MassacreStackSorting.TargetFaction => massacreStacks.OrderBy(x => x.TargetFaction).ThenBy(x => x.IssuingFaction),
                    MassacreStackSorting.Reward => massacreStacks.OrderByDescending(x => x.Reward),
                    MassacreStackSorting.Kills => massacreStacks.OrderByDescending(x => x.Kills),
                    MassacreStackSorting.Remaining => massacreStacks.OrderByDescending(x => x.KillsRemaining),
                    MassacreStackSorting.Difference => massacreStacks.OrderByDescending(x => x.KillDifference),
                    MassacreStackSorting.MissionCount => massacreStacks.OrderByDescending(x => x.ActiveMissionCount),
                    _ => massacreStacks.OrderBy(x => x.IssuingFaction),
                };
            }
        }

        private List<MassacreMissionVM> activeMissions = [];
        public IEnumerable<MassacreMissionVM> ActiveMissions
        {
            get
            {
                return Sorting switch
                {
                    MissionSorting.System => activeMissions.OrderBy(x => x.OriginSystemName).ThenBy(x => x.IssuingFaction),
                    MissionSorting.Station => activeMissions.OrderBy(x => x.OriginStationName).ThenBy(x => x.IssuingFaction),
                    MissionSorting.Faction => activeMissions.OrderBy(x => x.IssuingFaction).ThenBy(x => x.AcceptedTime),
                    MissionSorting.Target => activeMissions.OrderBy(x => x.TargetFaction).ThenBy(x => x.IssuingFaction),
                    MissionSorting.Kills => activeMissions.OrderByDescending(x => x.KillCount).ThenBy(x => x.IssuingFaction),
                    MissionSorting.Reward => activeMissions.OrderByDescending(x => x.Reward).ThenBy(x => x.IssuingFaction),
                    MissionSorting.Expiry => activeMissions.OrderBy(x => x.Expiry).ThenBy(x => x.IssuingFaction),
                    MissionSorting.Wing => activeMissions.OrderBy(x => x.Wing).ThenBy(x => x.IssuingFaction),
                    _ => activeMissions.OrderBy(x => x.AcceptedTime).ThenBy(x => x.IssuingFaction),
                };
            }
        }

        private List<MassacreMissionVM> completedMissions = [];
        public IEnumerable<MassacreMissionVM> CompletedMissions
        {
            get
            {
                return Sorting switch
                {
                    MissionSorting.System => completedMissions.OrderBy(x => x.OriginSystemName).ThenBy(x => x.IssuingFaction),
                    MissionSorting.Station => completedMissions.OrderBy(x => x.OriginStationName).ThenBy(x => x.IssuingFaction),
                    MissionSorting.Faction => completedMissions.OrderBy(x => x.IssuingFaction).ThenBy(x => x.AcceptedTime),
                    MissionSorting.Target => completedMissions.OrderBy(x => x.TargetFaction).ThenBy(x => x.IssuingFaction),
                    MissionSorting.Kills => completedMissions.OrderByDescending(x => x.KillCount).ThenBy(x => x.IssuingFaction),
                    MissionSorting.Reward => completedMissions.OrderByDescending(x => x.Reward).ThenBy(x => x.IssuingFaction),
                    MissionSorting.Expiry => completedMissions.OrderBy(x => x.Expiry).ThenBy(x => x.IssuingFaction),
                    MissionSorting.Wing => completedMissions.OrderBy(x => x.Wing).ThenBy(x => x.IssuingFaction),
                    _ => completedMissions.OrderBy(x => x.AcceptedTime).ThenBy(x => x.IssuingFaction),
                };
            }
        }

        public ObservableCollection<FactionStackVM> FactionStacks => StacksContainer.FactionStacks;
        public int ActiveMissionCount => activeMissions.Where(x => x.CurrentState == MissionState.Active).Count();
        public int RedirectedMissionCount => activeMissions.Where(x => x.CurrentState == MissionState.Redirected).Count();

        public bool HideCompletedStacks
        {
            get => settings.MassacreSettings.HideCompletedStacks;
            set
            {
                settings.MassacreSettings.HideCompletedStacks = value;
                OnPropertyChanged(nameof(HideCompletedStacks));
                OnPropertyChanged(nameof(Stacks));
            }
        }

        public MissionSorting Sorting
        {
            get => settings.MassacreSettings.MissionSorting;
            set
            {
                settings.MassacreSettings.MissionSorting = value;
                OnPropertyChanged(nameof(Sorting));
                OnPropertyChanged(nameof(ActiveMissions));
                OnPropertyChanged(nameof(CompletedMissions));
            }
        }

        private void OnStoreLive(object? sender, bool e)
        {
            if (e)
            {
                OnStacksUpdated(null, EventArgs.Empty);
                expiryTimeUpdateTimer.Change(new TimeSpan(0, 5, 0), new TimeSpan(0, 5, 0));
                OnModelLive(true);
            }
        }

        private void OnStacksUpdated(object? sender, EventArgs e)
        {
            var stacks = StacksContainer.Stacks;

            activeMissions = [.. stacks.Where(x => x.ActiveMissionCount > 0)
                                       .SelectMany(x => x.Missions)
                                       .Where(x => x.CurrentState < MissionState.Completed)
                                       .OrderBy(x => x.IssuingFaction)
                                       .ThenBy(m => m.AcceptedTime)];

            completedMissions = [.. stacks.SelectMany(x => x.Missions)
                                          .Where(x => x.CurrentState == MissionState.Completed)
                                          .OrderByDescending(x => x.CompletionTime)];

            OnCurrentStationChanged(null, null);
            OnPropertyChanged(nameof(Stacks));
            OnPropertyChanged(nameof(ActiveMissions));
            OnPropertyChanged(nameof(CompletedMissions));
            OnPropertyChanged(nameof(ActiveMissionCount));
            OnPropertyChanged(nameof(RedirectedMissionCount));
        }

        private void OnUpdateExpiry(object? state)
        {
            //Runs on a timer thread. The list is replaced rather than changed so is safe to loop through
            foreach (var mission in activeMissions)
            {
                mission.UpdateExpiryTime();
            }
        }
    }
}