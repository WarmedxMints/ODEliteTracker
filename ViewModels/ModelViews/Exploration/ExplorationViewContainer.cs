using EliteJournalReader;
using ODEliteTracker.Extensions;
using ODEliteTracker.Helpers;
using ODEliteTracker.Models;
using ODEliteTracker.Models.EventArgs;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.Interfaces;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODMVVM.Commands;
using ODMVVM.Events;
using ODMVVM.Extensions;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Exploration
{
    public sealed class ExplorationViewContainer : ODObservableObject, IExplorationView, ISharedInstance, IDisposable
    {
        private readonly SharedDataStore sharedData;
        private readonly SettingsStore settings;
        private readonly NotificationService notificationService;

        #region ctor and dispose
        public ExplorationViewContainer(SharedDataStore sharedData, SettingsStore settings, NotificationService notificationService)
        {
            this.sharedData = sharedData;
            this.settings = settings;
            this.notificationService = notificationService;

            this.sharedData.CurrentSystemChanged.Subscribe(StoreCurrentSystemChanged);
            this.sharedData.CurrentRouteChanged.Subscribe(CurrentRouteChanged);
            this.sharedData.SystemUpdated.Subscribe(SystemUpdated);
            this.sharedData.SystemBodiesUpdated.Subscribe(SystemBodiesUpdated);
            this.sharedData.BodyUpdated.Subscribe(BodyUpdated);
            this.sharedData.BodyAdded.Subscribe(BodyAdded);
            this.sharedData.DestinationUpdated.Subscribe(SharedData_DestinationUpdated);
            this.sharedData.OnBioDataUpdated.Subscribe(OnBioUpdated);
            this.sharedData.OnBioDataSold.Subscribe(OnBioSold);
            this.sharedData.CartoDataSold.Subscribe(OnCartoSold);
            this.settings.ExplorationViewSettings.ViewChanged.Subscribe(OnViewChanged);
            this.settings.ExplorationViewSettings.WorthMappingDetailsChanged.Subscribe(OnWorthMappingDetailsChanged);

            ChangeViewLayoutCommand = new ODRelayCommand<ExplorationViewMode>(ChangeViewLayout, (layout) => layout != CurrentMode);
            OpenSpanshCommand = new ODRelayCommand<StarSystemVM>(OpenSpansh, (system) => system != null);
            CopyToClipboardCommand = new ODRelayCommand<object?>(CopyToClipboard, (obj) => obj != null);
            SetBodyInfoDisplayCommand = new ODRelayCommand<BodyInfoDisplay>(SetBodyInfoDisplay);
        }

        internal void Initialise()
        {
            if (IsLive)
                return;
            StoreCurrentSystemChanged(null, sharedData.CurrentSystem);
            CurrentRouteChanged(null, sharedData.CurrentRoute);
            isLive = true;
            SharedInstanceLive.Invoke(this, true);
        }

        public void Dispose()
        {
            sharedData.CurrentSystemChanged.Unsubscribe(StoreCurrentSystemChanged);
            sharedData.CurrentRouteChanged.Unsubscribe(CurrentRouteChanged);
            sharedData.SystemUpdated.Unsubscribe(SystemUpdated);
            sharedData.SystemBodiesUpdated.Unsubscribe(SystemBodiesUpdated);
            sharedData.BodyUpdated.Unsubscribe(BodyUpdated);
            sharedData.BodyAdded.Unsubscribe(BodyAdded);
            sharedData.DestinationUpdated.Unsubscribe(SharedData_DestinationUpdated);
            sharedData.OnBioDataUpdated.Unsubscribe(OnBioUpdated);
            sharedData.OnBioDataSold.Unsubscribe(OnBioSold);
            sharedData.CartoDataSold.Unsubscribe(OnCartoSold);
            settings.ExplorationViewSettings.ViewChanged.Unsubscribe(OnViewChanged);
            settings.ExplorationViewSettings.WorthMappingDetailsChanged.Unsubscribe(OnWorthMappingDetailsChanged);
        }

        public bool SharedIsLive => IsLive;

        public ODEventHandler<bool> SharedInstanceLive { get; } = new();
        #endregion

        private bool isLive;
        public bool IsLive { get => isLive; set { isLive = value; OnPropertyChanged(nameof(IsLive)); } }

        #region Events
        public ODEventHandler<SystemBodyVM> ChangeSelectedBody { get; set; } = new();
        public ODEventHandler<TreeViewBodyVM> ChangedTvSelectedBody { get; set; } = new();
        public ODEventHandler<StarSystemVM?> CurrentSystemChanged { get; set; } = new();
        #endregion

        #region System Properties and Collections
        private StarSystemVM? currentSystem;
        public StarSystemVM? CurrentSystem
        {
            get => currentSystem;
            set
            {
                currentSystem = value;
                OnPropertyChanged(nameof(CurrentSystem));
                CurrentSystemChanged.Invoke(this, currentSystem);
            }
        }
        private SystemBodyVM? selectedBody;
        public SystemBodyVM? SelectedBody
        {
            get => selectedBody;
            set
            {
                if (selectedBody != value)
                {
                    SetSelectedBody(value);
                }
            }
        }

        private TreeViewBodyVM? tvSelectedBody;
        public TreeViewBodyVM? TvSelectedBody
        {
            get => tvSelectedBody;
            set
            {
                if (tvSelectedBody != null)
                    tvSelectedBody.IsSelected = false;
                tvSelectedBody = value;
                if (tvSelectedBody != null)
                    tvSelectedBody.IsSelected = true;
            }
        }

        public ObservableCollection<StarSystemVM> Route { get; private set; } = [];
        /// <summary>
        /// The systems in the route, each followed by its valuable bodies
        /// </summary>
        public ObservableCollection<RouteRowVM> RouteRows { get; } = [];

        internal void UpdateRouteRows()
        {
            if (!Application.Current.Dispatcher.CheckAccess())
            {
                Application.Current.Dispatcher.Invoke(UpdateRouteRows);
                return;
            }

            List<(StarSystemVM System, SystemBodyVM? Body)> wanted = [];
            foreach (var system in Route)
            {
                wanted.Add((system, null));
                wanted.AddRange(system.Bodies.Where(x => !x.IsNonBody && x.ScanState != ScanState.Dss && x.Valuable)
                                             .OrderBy(x => x.BodyID)
                                             .Select(x => (system, (SystemBodyVM?)x)));
            }

            RouteRows.MatchTo(wanted, x => (x.Owner, x.Body), x => (x.System, x.Body), x => new RouteRowVM(x.System, x.Body));
        }

        private ulong baseCartoValue;
        public ulong CartoValue => baseCartoValue + (currentSystem?.CommanderCartoValue ?? 0);
        public ulong CarrierCartoValue => (ulong)(CartoValue * MathsHelpers.CarrierRate);
        private long baseExoValue;
        private long baseExoBonus;
        public long ExoValue => baseExoValue + (currentSystem?.UnsoldExoValue ?? 0);
        public long ExoBonus => baseExoBonus + (currentSystem?.UnsoldExoBonus ?? 0);
        public long ExoValueWithoutBonus => ExoValue - ExoBonus;
        public bool HasExoBonus => ExoBonus > 0;
        #endregion

        #region Commands
        public ICommand ChangeViewLayoutCommand { get; }
        public ICommand OpenSpanshCommand { get; }
        public ICommand CopyToClipboardCommand { get; }
        public ICommand SetBodyInfoDisplayCommand { get; }

        private void SetBodyInfoDisplay(BodyInfoDisplay display)
        {
            if ((BodyDisplayOptions & display) == display)
            {
                BodyDisplayOptions &= ~display;
                OnPropertyChanged(nameof(BodyDisplayOptions));
                return;
            }
            BodyDisplayOptions |= display;
            OnPropertyChanged(nameof(BodyDisplayOptions));
        }

        private void ChangeViewLayout(ExplorationViewMode mode)
        {
            CurrentMode = mode;
        }

        private void OpenSpansh(StarSystemVM vM)
        {
            Helpers.StarSystemHelpers.OpenSystemPage(SystemWebSite.Spansh, vM);
        }

        private void CopyToClipboard(object? obj)
        {
            if (obj == null)
                return;

            if (obj is string s)
            {
                notificationService.SetClipboard(s);
                return;
            }

            notificationService.SetClipboard(obj.ToString());
        }
        #endregion

        #region View Properties
        public ExplorationViewSettings ViewSettings => settings.ExplorationViewSettings;
        public ExplorationControl Control1 { get => ViewSettings.GetControlView(0); set { ViewSettings.SetView(value, 0); OnPropertyChanged(nameof(Control1)); } }
        public ExplorationControl Control2 { get => ViewSettings.GetControlView(1); set { ViewSettings.SetView(value, 1); OnPropertyChanged(nameof(Control2)); } }
        public ExplorationControl Control3 { get => ViewSettings.GetControlView(2); set { ViewSettings.SetView(value, 2); OnPropertyChanged(nameof(Control3)); } }
        public ExplorationControl Control4 { get => ViewSettings.GetControlView(3); set { ViewSettings.SetView(value, 3); OnPropertyChanged(nameof(Control4)); } }
        public GridSize GridSize => ViewSettings.GridSize;
        public GridSize HorizontalGridSize => ViewSettings.HorizontalGridSize;
        public GridSize CartoDataGridSize => ViewSettings.CartoDataGridSize;
        public GridSize ExoDataGridSize => settings.ExoViewSettings.ExoDataGridSize;
        public ExplorationViewMode CurrentMode { get => ViewSettings.ViewMode; set { ViewSettings.ViewMode = value; OnPropertyChanged(nameof(CurrentMode)); } }
        public BodyInfoDisplay BodyDisplayOptions
        {
            get => ViewSettings.BodyDisplayOptions;
            set
            {
                ViewSettings.BodyDisplayOptions = value;
                OnPropertyChanged(nameof(BodyDisplayOptions));
            }
        }
        public DataGridHeadersVisibility BodyHeaders => ShowColumnHeaders ? DataGridHeadersVisibility.All : DataGridHeadersVisibility.Row;

        public CodexEntryHistory CodexRegion
        {
            get => settings.ExoViewSettings.CodexEntryHistory;
            set
            {
                settings.ExoViewSettings.CodexEntryHistory = value;
                OnPropertyChanged(nameof(CodexRegion));
            }
        }

        public bool ShowColumnHeaders
        {
            get => ViewSettings.ShowBodyColumnHeaders;
            set
            {
                ViewSettings.ShowBodyColumnHeaders = value;
                OnPropertyChanged(nameof(ShowColumnHeaders));
                OnPropertyChanged(nameof(BodyHeaders));
            }
        }

        private void OnViewChanged(object? sender, int e)
        {
            OnPropertyChanged(nameof(Control1));
            OnPropertyChanged(nameof(Control2));
            OnPropertyChanged(nameof(Control3));
            OnPropertyChanged(nameof(Control4));
        }
        #endregion

        #region System Methods
        public void SetSelectedBody(SystemBodyVM? e)
        {
            if (e == null)
            {
                selectedBody = null;
                TvSelectedBody = null;
                OnPropertyChanged(nameof(SelectedBody));
                OnPropertyChanged(nameof(TvSelectedBody));
                return;
            }
            selectedBody = e;
            var tvBody = currentSystem?.FindTreeBody(e);
            TvSelectedBody = tvBody;
            if (tvSelectedBody != null)
                ChangedTvSelectedBody?.Invoke(this, tvSelectedBody);
            OnPropertyChanged(nameof(SelectedBody));
            OnPropertyChanged(nameof(TvSelectedBody));
        }

        public void SetSelectedBody(TreeViewBodyVM? e)
        {
            if (e?.Body == null)
            {
                selectedBody = null;
                TvSelectedBody = null;
                OnPropertyChanged(nameof(SelectedBody));
                OnPropertyChanged(nameof(TvSelectedBody));
                return;
            }
            TvSelectedBody = e;
            selectedBody = e.Body;
            OnPropertyChanged(nameof(SelectedBody));
            OnPropertyChanged(nameof(TvSelectedBody));
        }

        private void CalcRouteDistances()
        {
            StarSystemVM? previous = currentSystem;
            double totalDistance = 0d;
            foreach (var system in Route)
            {
                if (previous == null)
                    continue;

                var distance = previous.Position.DistanceFrom(system.Position);
                totalDistance += distance;
                system.JumpDistanceToSystem = distance;
                system.JumpDistanceRemaining = totalDistance;
                previous = system;
            }
        }

        private StarSystemVM? GetSystem(StarSystem e)
        {
            if (currentSystem?.StarSystem.Address == e.Address)
                return currentSystem;

            return Route.FirstOrDefault(x => x.StarSystem.Address == e.Address);
        }

        private static void UpdateSystem(StarSystemVM? vm, SystemUpdatedEventArgs e)
        {
            if (vm == null)
                return;

            vm.UpdateSystem(e);
        }

        private void UpdateSystemBodies(StarSystemVM? vm, bool currentSystem = false)
        {
            if (vm == null)
                return;

            var updated = vm.UpdateBodies();

            if (currentSystem && updated != null && updated != selectedBody)
            {
                ChangeSelectedBody?.Invoke(this, updated);
            }
        }

        internal void SetCartoBaseValue()
        {
            baseCartoValue = sharedData.GetEstimatedBaseCartoValue();
            OnPropertyChanged(nameof(CartoValue));
            OnPropertyChanged(nameof(CarrierCartoValue));
        }

        internal void SetExoBaseValue()
        {
            baseExoValue = sharedData.GetEstimatedBaseExoValue();
            baseExoBonus = sharedData.GetEstimatedBaseExoBonus();
            OnExoValueChanged();
        }

        private void OnExoValueChanged()
        {
            OnPropertyChanged(nameof(ExoValue));
            OnPropertyChanged(nameof(ExoBonus));
            OnPropertyChanged(nameof(ExoValueWithoutBonus));
            OnPropertyChanged(nameof(HasExoBonus));
        }

        private void OnCartoSold(object? sender, EventArgs e)
        {
            SetCartoBaseValue();
        }
        #endregion

        #region Store Listeners
        private void StoreCurrentSystemChanged(object? sender, StarSystem? e)
        {
            Application.Current.Dispatcher.InvokeAsync(async () =>
            {

                if (e == null)
                {
                    CurrentSystem = null;
                    SelectedBody = null;
                    SetCartoBaseValue();
                    SetExoBaseValue();
                    OnPropertyChanged(nameof(CartoValue));
                    OnPropertyChanged(nameof(CarrierCartoValue));
                    return;
                }
                var inRoute = Route.FirstOrDefault(x => x.Address == e.Address);

                if (inRoute != null)
                {
                    CurrentSystem = inRoute;
                    var index = Route.IndexOf(inRoute);
                    //That system and any passed on the way
                    for (var i = 0; i < index + 1; i++)
                    {
                        Route.RemoveAt(0);
                    }
                    UpdateRouteRows();
                    //The system just left has to be added to the totals
                    SetCartoBaseValue();
                    SetExoBaseValue();
                    return;
                }
                CurrentSystem = new(e, settings, false);
                SelectedBody = CurrentSystem.Bodies.OrderBy(x => x.BodyID).FirstOrDefault(x => x.IsPlanet);
                SetCartoBaseValue();
                SetExoBaseValue();

                await CheckSystemWithAPI(CurrentSystem, true);
            });
        }

        // Counts the routes that have been sent, so that only the newest is shown
        private int routeVersion;

        private void CurrentRouteChanged(object? sender, List<StarSystem> systems)
        {
            var version = Interlocked.Increment(ref routeVersion);
            StarSystem[] route = systems is null ? [] : [.. systems];

            Task.Run(async () =>
            {
                var systemsToAdd = route.Select(x => new StarSystemVM(x, settings, false)).ToList();

                // Several can come at once, so the list is changed in one go and a route that is no longer the newest is left out.
                // Otherwise the systems of two routes end up in it
                var isShown = await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    if (version != routeVersion)
                        return false;

                    //Where the commander is now and any passed on the way
                    var current = systemsToAdd.FindIndex(x => x.Address == sharedData.CurrentSystem?.Address);
                    systemsToAdd.RemoveRange(0, current + 1);

                    Route.ClearCollection();
                    Route.AddRange(systemsToAdd);
                    CalcRouteDistances();
                    UpdateRouteRows();
                    return true;
                });

                if (!isShown)
                    return;

                foreach (var system in systemsToAdd)
                {
                    if (version != routeVersion)
                        return;
                    await CheckSystemWithAPI(system, true).ConfigureAwait(false);
                }
            });
        }

        private void OnWorthMappingDetailsChanged(object? sender, EventArgs e)
        {
            CurrentSystem?.UpdateWorthMapping();
            foreach (var system in Route.ToList())
                system.UpdateWorthMapping();
            //Only the valuable bodies are in the route
            UpdateRouteRows();
        }

        private void SystemUpdated(object? sender, SystemUpdatedEventArgs e)
        {
            if (CurrentSystem?.Address == e.System.Address)
            {
                UpdateSystem(CurrentSystem, e);
                return;
            }

            var inRoute = Route.FirstOrDefault(x => x.Address == e.System.Address);

            if (inRoute != null)
            {
                UpdateSystem(inRoute, e);
                CalcRouteDistances();
            }
        }

        private void SystemBodiesUpdated(object? sender, StarSystem e)
        {
            if (CurrentSystem?.Address == e.Address)
            {
                UpdateSystemBodies(CurrentSystem, true);
                OnPropertyChanged(nameof(CartoValue));
                OnPropertyChanged(nameof(CarrierCartoValue));
                return;
            }

            var inRoute = Route.FirstOrDefault(x => x.Address == e.Address);

            if (inRoute != null)
            {
                UpdateSystemBodies(inRoute);
                UpdateRouteRows();
            }
        }

        private void BodyUpdated(object? sender, BodyUpdatedEventArgs e)
        {
            var system = GetSystem(e.Body.Owner);

            if (system == null)
                return;

            var (bodyUpdated, body) = system.UpdateBody(e);
            //Only change the select body from a scan when it's an FSS scan update
            if (bodyUpdated && body != null && e.EventType != JournalTypeEnum.FSSAllBodiesFound &&
                body.ScanState == ScanState.Fss && body != selectedBody)
            {
                ChangeSelectedBody?.Invoke(this, body);
            }
            OnPropertyChanged(nameof(CartoValue));
            OnPropertyChanged(nameof(CarrierCartoValue));
        }

        private void BodyAdded(object? sender, BodyAddedEventArgs e)
        {
            var system = GetSystem(e.Body.Owner);

            if (system == null)
                return;
            var (_, bodyAdded, body) = system.AddBody(e.Body);
            if (system == currentSystem && bodyAdded)
            {
                ChangeSelectedBody?.Invoke(this, body);
            }
        }

        private void SharedData_DestinationUpdated(object? sender, SystemDestination e)
        {
            var body = currentSystem?.Bodies.FirstOrDefault(x => string.Equals(x.BodyName, e.Name, StringComparison.InvariantCultureIgnoreCase));

            if (body != null && body != selectedBody)
            {
                ChangeSelectedBody?.Invoke(this, body);
            }
        }

        private void OnBioUpdated(object? sender, OrganicScanItem e)
        {
            if (CurrentSystem == null)
                return;

            var body = CurrentSystem.Bodies.FirstOrDefault(x => x.BodyID == e.Body.BodyId);

            if (body == null)
                return;

            body.UpdateOrganicInfo(e);
            if (e.ScanStage == EliteJournalReader.OrganicScanStage.Analyse)
                OnExoValueChanged();
        }

        private void OnBioSold(object? sender, EventArgs e)
        {
            SetExoBaseValue();
        }
        #endregion

        #region Api Methods
        private async Task<(bool systemUpdated, bool bodiesUpdated)> CheckSystemWithAPI(StarSystemVM starSystem, bool recheck)
        {
            if (!recheck && DateTime.UtcNow - starSystem.StarSystem.LastAPICheck < TimeSpan.FromHours(1))
                return (false, false);

            return await sharedData.UpdateSystemFromAPI(starSystem.StarSystem).ConfigureAwait(true);
        }
        #endregion
    }
}