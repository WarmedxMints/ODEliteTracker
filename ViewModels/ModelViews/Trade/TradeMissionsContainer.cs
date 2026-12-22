using ODEliteTracker.Models.Missions;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Stores;
using ODMVVM.Events;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.Trade
{
    /// <summary>
    /// Builds the trade missions and commodity totals. Shared by the trade view and overlay
    /// </summary>
    public sealed class TradeMissionsContainer : ODObservableObject, ISharedInstance
    {
        private readonly TradeMissionStore missionStore;
        private readonly MissionBoostSettings boost;
        private readonly List<TradeMissionVM> missions = [];

        public TradeMissionsContainer(TradeMissionStore missionStore, SettingsStore settings)
        {
            this.missionStore = missionStore;
            boost = settings.MissionBoostSettings;

            this.missionStore.StoreLive += OnStoreLive;
            this.missionStore.OnMissionAddedEvent += OnMissionAdded;
            this.missionStore.OnMissionUpdatedEvent += OnMissionUpdated;
            this.missionStore.OnMissionsUpdatedEvent += OnMissionsUpdated;
            this.missionStore.OnCargoDepot += OnMissionUpdated;

            if (this.missionStore.IsLive)
                OnStoreLive(this.missionStore, true);
        }

        public void Dispose()
        {
            missionStore.StoreLive -= OnStoreLive;
            missionStore.OnMissionAddedEvent -= OnMissionAdded;
            missionStore.OnMissionUpdatedEvent -= OnMissionUpdated;
            missionStore.OnMissionsUpdatedEvent -= OnMissionsUpdated;
            missionStore.OnCargoDepot -= OnMissionUpdated;
        }

        public bool SharedIsLive => missionStore.IsLive;
        public ODEventHandler<bool> SharedInstanceLive { get; } = new();

        /// <summary>
        /// Fired after any change to the missions, once the totals have been rebuilt
        /// </summary>
        public ODEventHandler MissionsUpdated { get; } = new();

        public IReadOnlyList<TradeMissionVM> Missions => missions;

        /// <summary>
        /// Replaced rather than changed, so is safe to loop through from another thread
        /// </summary>
        public IReadOnlyList<TradeMissionVM> ActiveMissions { get; private set; } = [];

        private CommodityTradeStackVM? commodityTradeStack;
        public CommodityTradeStackVM? CommodityTradeStack
        {
            get => commodityTradeStack;
            private set
            {
                commodityTradeStack = value;
                OnPropertyChanged(nameof(CommodityTradeStack));
            }
        }

        private void OnStoreLive(object? sender, bool e)
        {
            if (e)
                BuildMissions();

            SharedInstanceLive.Invoke(this, e);
        }

        private void OnMissionsUpdated(object? sender, EventArgs e)
        {
            BuildMissions();
        }

        private void OnMissionAdded(object? sender, TradeMission e)
        {
            if (missions.Any(x => x.MissionID == e.MissionID))
                return;

            missions.Add(new(e, boost));
            BuildTotals();
        }

        private void OnMissionUpdated(object? sender, TradeMission e)
        {
            var known = missions.FirstOrDefault(x => x.MissionID == e.MissionID);

            if (known == null)
                return;

            known.Update(e);
            BuildTotals();
        }

        private void BuildMissions()
        {
            missions.Clear();
            missions.AddRange(missionStore.Missions.Select(x => new TradeMissionVM(x, boost)));
            BuildTotals();
        }

        private void BuildTotals()
        {
            ActiveMissions = [.. missions.Where(x => x.CurrentState < MissionState.Completed)];
            CommodityTradeStack = new(ActiveMissions);
            MissionsUpdated.Invoke(this, EventArgs.Empty);
        }
    }
}
