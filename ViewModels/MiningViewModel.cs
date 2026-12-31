using ODEliteTracker.Database;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Ship;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews;
using ODEliteTracker.ViewModels.ModelViews.Mining;
using ODEliteTracker.ViewModels.PopOuts;
using ODJournalDatabase.Database.Interfaces;
using ODMVVM.Commands;
using ODMVVM.Extensions;
using ODMVVM.Helpers.Mining;
using ODMVVM.Services.GalaxyApi;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels
{
    public sealed class MiningViewModel : ODViewModel
    {
        public override string ToString()
        {
            return Loc.Get("Mining Tracker");
        }

        public MiningViewModel(MiningDataStore miningData, SharedDataStore sharedData, PopOutService popOutService, SettingsStore settings, ISharedInstancePool pool,
                               GalaxyApiClient galaxyApi, SpanshClient spansh, NotificationService notifications, AppLogService appLog, RigStore rigs,
                               IODDatabaseProvider database)
        {
            this.miningData = miningData;
            this.sharedData = sharedData;
            this.popOutService = popOutService;
            this.settings = settings;
            Finder = new(galaxyApi, spansh, sharedData, () => this.settings.MiningViewSettings, notifications.SetClipboard, appLog);
            Guide = new(FindHotspots);
            Rigs = rigs;
            FarRigAlert = new(settings);
            RigMaps = new((ODEliteTrackerDatabaseProvider)database, rigs, sharedData, notifications, settings.MiningViewSettings, OpenInCompass);
            //Leased before subscribing to the store so the containers are up to date when we are told it is live
            sessionLease = pool.Acquire<MiningCurrentSessionContainer>();
            prospectorLease = pool.Acquire<MiningProspectorContainer>();
            CurrentContainer.SessionUpdated += OnCurrentSessionUpdated;

            SelectSession = new ODRelayCommand<MiningSessionVM>(OnSelectSession,
                (obj) =>
                {
                    if (obj is MiningSessionVM vm)
                    {
                        return vm != null;
                    }
                    return false;
                });
            OpenPopOut = new ODRelayCommand<Type>(OnOpenPopOut);

            this.miningData.StoreLive += OnStoreLive;
            this.miningData.SessionsUpdated += OnPreviousSessionsUpdated;

            this.sharedData.ShipChangedEvent += OnShipChanged;
            this.sharedData.ShipCargoUpdatedEvent += OnCargoUpdated;

            if (this.miningData.IsLive)
                OnStoreLive(this.miningData, true);
        }

        public override void Dispose()
        {
            miningData.StoreLive -= OnStoreLive;
            miningData.SessionsUpdated -= OnPreviousSessionsUpdated;
            CurrentContainer.SessionUpdated -= OnCurrentSessionUpdated;
            sharedData.ShipChangedEvent -= OnShipChanged;
            sharedData.ShipCargoUpdatedEvent -= OnCargoUpdated;
            Finder.Dispose();
            RigMaps.Dispose();
            sessionLease.Dispose();
            prospectorLease.Dispose();
        }

        private const int FinderTab = 1;

        private readonly MiningDataStore miningData;
        private readonly SharedDataStore sharedData;
        private readonly PopOutService popOutService;
        private readonly SettingsStore settings;
        private readonly InstanceLease<MiningCurrentSessionContainer> sessionLease;
        private readonly InstanceLease<MiningProspectorContainer> prospectorLease;

        public override bool IsLive => miningData.IsLive;

        public MiningCurrentSessionContainer CurrentContainer => sessionLease.Instance;
        public MiningProspectorContainer ProspectorContainer => prospectorLease.Instance;

        public HotspotFinderVM Finder { get; }
        public MiningGuideVM Guide { get; }
        public RigStore Rigs { get; }
        public FarRigAlertVM FarRigAlert { get; }
        public RigMapsVM RigMaps { get; }

        public int SelectedTab
        {
            get => settings.MiningViewSettings.SelectedTab;
            set
            {
                settings.MiningViewSettings.SelectedTab = value;
                OnPropertyChanged(nameof(SelectedTab));
            }
        }

        private void FindHotspots(MiningMineral mineral)
        {
            Finder.Show(mineral);
            SelectedTab = FinderTab;
        }

        private MiningSessionVM? selectedSession;
        public MiningSessionVM? SelectedSession
        {
            get => selectedSession;
            set
            {
                if (selectedSession != null)
                    selectedSession.IsSelected = false;
                selectedSession = value;
                if (selectedSession != null)
                    selectedSession.IsSelected = true;
                if (value != null)
                    selectedSession?.SessionUpdated(value.Session);
                OnPropertyChanged(nameof(SelectedSession));
            }
        }

        private ObservableCollection<MiningSessionVM> previousSessions = [];
        public ObservableCollection<MiningSessionVM> PreviousSessions
        {
            get => previousSessions;
            set
            {
                previousSessions = value;
                OnPropertyChanged(nameof(PreviousSessions));
            }
        }

        private ShipInfoVM? currentShip;
        public ShipInfoVM? CurrentShip
        {
            get => currentShip;
            set
            {
                currentShip = value;
                OnPropertyChanged(nameof(CurrentShip));
            }
        }

        #region Commands
        public ICommand SelectSession { get; }
        public ICommand OpenPopOut { get; }

        private void OnSelectSession(MiningSessionVM vM)
        {
            SelectedSession = vM;
        }
        private void OpenInCompass(RigMap map)
        {
            if (!popOutService.ActiveViews.OfType<CompassPopOutViewModel>().Any())
                popOutService.OpenPopOut<CompassPopOutViewModel>(settings.SelectedCommanderID);

            var (latitude, longitude) = map.GetDestination();
            foreach (var compass in popOutService.ActiveViews.OfType<CompassPopOutViewModel>())
                compass.SetTarget(new(map.SystemAddress, map.BodyName, latitude, longitude));
        }
        private void OnOpenPopOut(Type type)
        {
            popOutService.OpenPopOut(type, settings.SelectedCommanderID);
        }
        #endregion

        private void OnStoreLive(object? sender, bool e)
        {
            if (e)
            {
                OnPreviousSessionsUpdated(miningData, EventArgs.Empty);
                OnShipChanged(sharedData, sharedData.CurrentShipInfo);
                OnCargoUpdated(sharedData, sharedData.CurrentShipInfo);
                OnCurrentSessionUpdated(null, EventArgs.Empty);
            }
            OnModelLive(e);
        }

        private void OnShipChanged(object? sender, ShipInfo? e)
        {
            CurrentShip = e == null ? null : new(e);
        }

        private void OnCargoUpdated(object? sender, ShipInfo? e)
        {
            if (e == null)
                return;
            CurrentShip?.OnCargoUpdated(e.Cargo, "Limpet");
        }

        private void OnPreviousSessionsUpdated(object? sender, EventArgs e)
        {
            PreviousSessions.ClearCollection();

            if (miningData.Sessions.Count == 0)
                return;

            var orderedSessions = miningData.Sessions.OrderByDescending(x => x.TimeStarted).Select(x => new MiningSessionVM(x));

            PreviousSessions.AddRange(orderedSessions);

            if (CurrentContainer.CurrentSession == null)
            {
                SelectedSession = PreviousSessions.FirstOrDefault();
            }
        }

        private void OnCurrentSessionUpdated(object? sender, EventArgs e)
        {
            if (CurrentContainer.CurrentSession == null)
            {
                SelectedSession = PreviousSessions.FirstOrDefault();
                return;
            }

            SelectedSession = CurrentContainer.CurrentSession;
        }
    }
}