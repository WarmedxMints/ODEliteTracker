using Newtonsoft.Json;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.EventArgs;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Models.Spansh;
using ODEliteTracker.Database;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Commands;
using ODMVVM.Events;
using ODMVVM.Extensions;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using Position = ODEliteTracker.Models.Galaxy.Position;

namespace ODEliteTracker.ViewModels
{
    public enum AddSystemToRouteEnum
    {
        AtStart,
        BeforeSelected,
        AfterSelected,
        AtEnd
    }
    public sealed class ColonisationRoutePlannerViewModel : ODObservableObject, IDisposable, ISharedInstance
    {
        private readonly ColonisationStore store;
        private readonly SharedDataStore sharedData;
        private readonly NotificationService notification;
        private readonly SettingsStore settings;
        private readonly PopOutService popOutService;
        private static readonly NLog.Logger logger = NLog.LogManager.GetCurrentClassLogger();

        private readonly SpanshClient spanshClient;
        private readonly EdsmSystemSearch edsm;
        private readonly ODEliteTrackerDatabaseProvider savedScans;
        private readonly JournalManager journalManager;
        private readonly IDisposable autoCopyRegistration;
        private bool isBusy = true;
        public bool IsBusy { get => isBusy; set { isBusy = value; SharedInstanceLive.Invoke(this, value); OnPropertyChanged(nameof(IsBusy)); OnPropertyChanged(nameof(IsLoaded)); } }
        public bool IsLoaded => !IsBusy;
        public ColonyRouteFinderViewModel RouteFinder { get; }
        public ColonisationRoutePlannerViewModel(ColonisationStore store,
                                                 SharedDataStore sharedData,
                                                 NotificationService notification,
                                                 SettingsStore settings,
                                                 PopOutService popOutService,
                                                 SpanshClient spanshClient,
                                                 EdsmSystemSearch edsm,
                                                 IODDatabaseProvider databaseProvider,
                                                 IManageJournalEvents journalManager,
                                                 AutoCopyService autoCopy,
                                                 ColonyRouteFinderViewModel routeFinder)
        {
            RouteFinder = routeFinder;
            this.store = store;
            this.sharedData = sharedData;
            this.notification = notification;
            this.settings = settings;
            this.popOutService = popOutService;
            this.spanshClient = spanshClient;
            this.edsm = edsm;
            savedScans = (ODEliteTrackerDatabaseProvider)databaseProvider;
            this.journalManager = (JournalManager)journalManager;
            store.StoreLive += Store_StoreLive;
            autoCopyRegistration = autoCopy.Register(AutoCopySource.Colonisation, () => settings.ColonisationSettings.RouteAutoCopyMode, GetNextToCopy, _ => !IsBusy);

            sharedData.CurrentSystemChanged += OnCurrentSystemChanged;
            sharedData.SystemUpdated += OnSystemUpdated;
            settings.ColonisationSettings.StraightLineStarPosChanged += ColonisationSettings_StraightLineStarPosChanged;
            settings.ColonisationSettings.StraightLineEndPosChanged += ColonisationSettings_StraightLineEndPosChanged;

            RemoveAfterSelectedCommand = new ODRelayCommand(RemoveAfterSelected, (_) => SelectedSystem != null);
            ToggleSelectedHubCommand = new ODRelayCommand(ToggleSelectedHub, (_) => SelectedSystem != null);
            ToggleSelectedBuiltCommand = new ODRelayCommand(ToggleSelectedBuilt, (_) => SelectedSystem != null);
            DeleteSelectedSystemCommand = new ODRelayCommand(DeleteSelectedSystem, (_) => SelectedSystem != null);
            SetClipboardCommand = new ODRelayCommand<string>(SetClipboard, (_) => SelectedSystem != null);
            SaveRouteCommand = new ODRelayCommand(SaveRoute, (_) => DataChanged);
            ReloadFromDatabaseCommand = new ODRelayCommand((_) => LoadFromDatabase());
            SetSelctedAsTargetCommand = new ODRelayCommand(SetSelectedAsTarget, (_) => SelectedSystem != null && SelectedSystem.SystemAddress != targetSystem?.SystemAddress);

            SetStartAsSelectedCommand = new ODRelayCommand(SetStartAsSelected, (_) => SelectedSystem != null);
            SetStartAsCurrentCommand = new ODRelayCommand(SetStartAsCurrent, (_) => sharedData.CurrentSystem != null);
            SetEndAsSelectedCommand = new ODRelayCommand(SetEndAsSelected, (_) => SelectedSystem != null);
            SetEndAsCurrentCommand = new ODRelayCommand(SetEndAsCurrent, (_) => sharedData.CurrentSystem != null);
            SetEndAsTargetCommand = new ODRelayCommand(SetEndAsTargetSystem, (_) => TargetSystem != null);
            AddCurrentSystemToRouteCommand = new ODRelayCommand<AddSystemToRouteEnum>(AddCurrentToRoute, (x) => CanAddCurrentSystem(x));
            SelectCurrentSystemCommand = new ODRelayCommand(SelectCurrentSystem, (x) => RouteSystems.Any(x => x.SystemAddress == sharedData.CurrentSystem?.Address));
            ImportCommandersRouteCommand = new ODRelayCommand<JournalCommanderVM>(ImportCmdrsRoute, (x) => x != null);
            OpenSystemWebPageCommand = new ODRelayCommand<SystemWebSite>(OpenSystemWebPage, (_) => SelectedSystem != null);
            OpenPopOut = new ODRelayCommand<Type>(OnOpenPopOut);

            if (store.IsLive)
            {
                _ = OnStoreLive(null, true);
            }
        }

        private void OpenSystemWebPage(SystemWebSite site)
        {
            if (SelectedSystem == null)
                return;

            StarSystemHelpers.OpenSystemPage(site, SelectedSystem);
        }

        private void ImportCmdrsRoute(JournalCommanderVM vM)
        {
            store.ImportCommandersColonisationRoute(vM.Id);
            var routeSystems = store.RouteSystems.Where(x => x.HopNumber >= 0).Select(x => new ColonisationRouteSystemVM(x, this)).ToList();

            if (routeSystems.Count == 0)
                return;

            RouteSystems.ClearCollection();
            RouteSystems.AddRange(routeSystems);
            TargetSystem = store.RouteSystems.Where(x => x.HopNumber == -1).Select(x => new ColonisationRouteSystemVM(x, this)).FirstOrDefault();
            CalcDistances();
            CalcLineValues();
            DataChanged = true;
        }

        private void OnOpenPopOut(Type type)
        {
            popOutService.OpenPopOut(type, settings.SelectedCommanderID);
        }

        private void ColonisationSettings_StraightLineEndPosChanged(object? sender, EventArgs e)
        {
            OnPropertyChanged(nameof(EndPos));
            CalcLineValues();
        }

        private void ColonisationSettings_StraightLineStarPosChanged(object? sender, EventArgs e)
        {
            OnPropertyChanged(nameof(StartPos));
            CalcLineValues();
        }

        private void OnCurrentSystemChanged(object? sender, StarSystem? e)
        {
            if (e == null)
                return;
            CalcLineValues();

            var routeSystem = RouteSystems.FirstOrDefault(x => x.SystemAddress == e.Address);

            if (routeSystem == null)
                return;

            var colonised = e.FactionCount > 1;

            if (!routeSystem.Built && colonised)
            {
                routeSystem.Built = true;
                CalcDistances();
                DataChanged = true;
            }

            if (AutoSelect)
            {
                SelectedSystem = routeSystem;
            }
        }

        private void OnSystemUpdated(object? sender, SystemUpdatedEventArgs e)
        {
            // The rest of the stars may only be found with the FSS
            if (e.EventType is not (EliteJournalReader.JournalTypeEnum.FSSDiscoveryScan or EliteJournalReader.JournalTypeEnum.FSSAllBodiesFound))
                return;
            var routeSystem = RouteSystems.FirstOrDefault(x => x.SystemAddress == e.System.Address);

            if (routeSystem == null)
                return;

            UpdateBodyCountFromScan(routeSystem, e.System);
        }

        private void UpdateBodyCountFromScan(ColonisationRouteSystemVM routeSystem, StarSystem system)
        {
            Application.Current.Dispatcher.InvokeAsync(async () =>
            {
                //The game will fire the event before the scan events
                //We are in no rush to update the data so we will give it a second
                await Task.Delay(1000);
                if (RouteSystems.Contains(routeSystem))
                    SetCounts(routeSystem, system.DiscoveredBodyCount, GetStarCount(system), false);
            });
        }

        private string? GetNextToCopy(StarSystem? current)
        {
            return current is null ? null : AutoCopyService.GetNextOnRoute([.. RouteSystems.Select(x => (x.SystemAddress, x.SystemName, x.Built))],
                                                                           current.Address,
                                                                           RouteClipboardBehavior);
        }

        #region Route Planner
        public ICommand RemoveAfterSelectedCommand { get; }
        public ICommand ToggleSelectedHubCommand { get; }
        public ICommand ToggleSelectedBuiltCommand { get; }
        public ICommand DeleteSelectedSystemCommand { get; }
        public ICommand SetClipboardCommand { get; }
        public ICommand SaveRouteCommand { get; }
        public ICommand ReloadFromDatabaseCommand { get; }
        public ICommand SetSelctedAsTargetCommand { get; }
        public ICommand AddCurrentSystemToRouteCommand { get; }
        public ICommand SelectCurrentSystemCommand { get; }
        public ICommand OpenPopOut { get; }
        public ICommand ImportCommandersRouteCommand { get; }
        public ICommand OpenSystemWebPageCommand { get; }
        private ObservableCollection<ColonisationRouteSystemVM> routeSystems = [];
        public ObservableCollection<ColonisationRouteSystemVM> RouteSystems { get => routeSystems; set { routeSystems = value; OnPropertyChanged(); } }

        private ColonisationRouteSystemVM? targetSystem;
        public ColonisationRouteSystemVM? TargetSystem { get => targetSystem; set { targetSystem = value; OnPropertyChanged(); } }

        private ColonisationRouteSystemVM? selectedSystem;
        public ColonisationRouteSystemVM? SelectedSystem
        {
            get => selectedSystem;
            set
            {
                selectedSystem = value;
                selectedSystem?.Selected(RouteSystems.FirstOrDefault(), targetSystem);
                if (selectedSystem != null && !IsBusy)
                {
                    settings.ColonisationSettings.SelectedPlannerAddress = selectedSystem.SystemAddress;
                    SelectedSystemChanged?.Invoke(this, selectedSystem);
                }
                OnPropertyChanged();
            }
        }
        public ObservableCollection<JournalCommanderVM> LiveCommanders { get; } = [];
        public bool HaveCommders => LiveCommanders.Count > 0;
        private bool dataChanged;
        public bool DataChanged
        {
            get => dataChanged;
            private set
            {
                dataChanged = value;
                if (value)
                    unsavedWarningShown = false;
                ApplyRouteFilter();
            }
        }
        public bool FilterBeforeLastCompletedHub
        {
            get => settings.ColonisationSettings.FilterBeforeLastCompletedHub;
            set
            {
                settings.ColonisationSettings.FilterBeforeLastCompletedHub = value;
                ApplyRouteFilter();
                OnPropertyChanged(nameof(FilterBeforeLastCompletedHub));
            }
        }
        public bool UseSpansh { get => settings.ColonisationSettings.CheckSpansh; set { settings.ColonisationSettings.CheckSpansh = value; OnPropertyChanged(); } }
        public bool AutoSelect { get => settings.ColonisationSettings.AutoSelect; set { settings.ColonisationSettings.AutoSelect = value; OnPropertyChanged(); } }
        public ColonisationRouteClipboardBehavior RouteClipboardBehavior { get => settings.ColonisationSettings.RouteClipboardBehavior; set { settings.ColonisationSettings.RouteClipboardBehavior = value; OnPropertyChanged(); OnPropertyChanged(nameof(ClipboardBehaviourText)); OnPropertyChanged(nameof(IsAutoCopyOn)); } }
        public bool IsAutoCopyOn => RouteClipboardBehavior != ColonisationRouteClipboardBehavior.DoNothing;
        public bool CopyOnGalaxyMap
        {
            get => settings.ColonisationSettings.RouteCopyOnGalaxyMap;
            set
            {
                settings.ColonisationSettings.RouteCopyOnGalaxyMap = value;
                OnPropertyChanged();
            }
        }
        public string ClipboardBehaviourText
        {
            get
            {
                return RouteClipboardBehavior switch
                {
                    ColonisationRouteClipboardBehavior.DoNothing => Loc.Get("Do not copy to clipboard"),
                    ColonisationRouteClipboardBehavior.CopyIfNotBuilt => Loc.Get("Copy the next system on the route to the clipboard if it is not marked as built"),
                    ColonisationRouteClipboardBehavior.CopyNext => Loc.Get("Copy the next system on the route to the clipboard"),
                    ColonisationRouteClipboardBehavior.CopyPrevious => Loc.Get("Copy the previous system on the route to the clipboard"),
                    _ => string.Empty,
                };
            }
        }

        public string TargetSystemText => targetSystem == null ?
            string.Empty : Loc.Format($"{targetSystem.Distance:N2} ly away from {targetSystem.SystemName}");
        internal ODEventHandler DataChangedWarning = new();
        internal ODEventHandler OnViewModelLive = new();
        internal ODEventHandler<ColonisationRouteSystemVM> SelectedSystemChanged = new();
        private async void Store_StoreLive(object? sender, bool e) => await OnStoreLive(sender, e);

        private async Task OnStoreLive(object? sender, bool e)
        {
            if (e)
            {
                var cmdrs = journalManager.Commanders.Where(x => !x.IsHidden && !x.IsLegacy && x.Id != journalManager.SelectedCommander?.Id)
                                             .Select(x => new JournalCommanderVM(x));

                LiveCommanders.ClearCollection();
                LiveCommanders.AddRange(cmdrs);
                OnPropertyChanged(nameof(HaveCommders));
                // The straight line tool doesn't need a route
                CalcLineValues();
                if (store.RouteSystems.Any() == false)
                {
                    IsBusy = false;
                    return;
                }
                await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    LoadFromDatabase();

                    IsBusy = false;
                    ApplyRouteFilter();
                    OnViewModelLive?.Invoke(this, EventArgs.Empty);
                });
                return;
            }
        }

        private void LoadFromDatabase()
        {
            RouteSystems.ClearCollection();
            var routeSystems = store.RouteSystems.Where(x => x.HopNumber >= 0).Select(x => new ColonisationRouteSystemVM(x, this)).ToList();
            RouteSystems.AddRange(routeSystems);

            Application.Current.Dispatcher.Invoke(() =>
            {
                TargetSystem = store.RouteSystems.Where(x => x.HopNumber == -1).Select(x => new ColonisationRouteSystemVM(x, this)).FirstOrDefault();
                _ = CheckAllSystemCounts(false);
                CalcDistances();
                if (settings.ColonisationSettings.SelectedPlannerAddress > 0)
                {
                    SelectedSystem = RouteSystems.FirstOrDefault(x => x.SystemAddress == settings.ColonisationSettings.SelectedPlannerAddress);
                }
                SelectedSystem ??= RouteSystems.LastOrDefault(x => x.Built);
                DataChanged = false;
            });
        }

        internal bool ShouldCheckSpansh => settings.ColonisationSettings.CheckSpansh;

        internal Task<bool> CheckAllSystemCounts(bool checkOnline) => UpdateSystemCounts([.. RouteSystems], checkOnline);

        internal Task<bool> UpdateSystemBodyCounts(ColonisationRouteSystemVM routeSystem, bool checkOnline) => UpdateSystemCounts([routeSystem], checkOnline);

        /// <summary>From the journals first, then Spansh, and EDSM for what is still missing.</summary>
        /// <returns>True when anything changed.</returns>
        private async Task<bool> UpdateSystemCounts(IReadOnlyList<ColonisationRouteSystemVM> toCheck, bool checkOnline)
        {
            // Where it is known that some bodies haven't been scanned, so there could be more stars
            var partlyScanned = new HashSet<ulong>();
            var updated = false;

            bool NeedsCounts(ColonisationRouteSystemVM system) => system.BodyCount <= 0 || system.StarCount <= 0 || partlyScanned.Contains(system.SystemAddress);
            bool NeedsCheck(ColonisationRouteSystemVM system) => NeedsCounts(system) || !system.Built;

            void Update(ColonisationRouteSystemVM system, int bodies, int stars, bool allScanned, bool built)
            {
                // The route can be changed or reloaded while waiting for a website
                if (!RouteSystems.Contains(system))
                    return;

                if (allScanned)
                    partlyScanned.Remove(system.SystemAddress);
                else if (bodies > 0)
                    partlyScanned.Add(system.SystemAddress);
                updated |= SetCounts(system, bodies, stars, built);
            }

            foreach (var system in toCheck.Where(NeedsCheck))
            {
                if (sharedData.Systems.TryGetValue(system.SystemAddress, out var known))
                    Update(system, known.DiscoveredBodyCount, GetStarCount(known), known.AllBodiesFound, IsColonised(known.ControllingFaction));
            }

            // Your own past scans of a system (any commander, full history), the same source the map uses.
            // Fills systems you have honked before without asking Spansh or EDSM.
            foreach (var system in toCheck.Where(NeedsCounts).ToList())
            {
                if (isDisposing)
                    return updated;

                var saved = await savedScans.GetSystemScansAsync(system.SystemAddress);
                var (bodies, stars, allFound) = SystemMapHelper.GetSavedCounts(system.SystemAddress, system.SystemName, saved);
                if (bodies > 0 || stars > 0)
                    Update(system, bodies, stars, allFound, system.Built);
            }

            if (checkOnline)
            {
                foreach (var system in toCheck.Where(NeedsCheck).ToList())
                {
                    if (isDisposing)
                        return updated;
                    if (await GetFromSpansh(system.SystemAddress) is not { } found)
                        continue;

                    var stars = found.Bodies.Count(x => x.Type == "Star");
                    var scanned = stars + found.Bodies.Count(x => x.Type == "Planet");
                    Update(system, found.BodyCount, stars, found.BodyCount > 0 && scanned >= found.BodyCount, IsColonised(found.ControllingFaction?.Name));
                }
                await UpdateFromEdsm(toCheck.Where(NeedsCheck).ToList(), NeedsCounts, Update);
            }

            if (updated)
                CalcDistances();
            return updated;
        }

        private async Task UpdateFromEdsm(List<ColonisationRouteSystemVM> toCheck, Func<ColonisationRouteSystemVM, bool> needsCounts, Action<ColonisationRouteSystemVM, int, int, bool, bool> update)
        {
            if (toCheck.Count == 0 || isDisposing)
                return;

            try
            {
                var found = (await edsm.GetSystemsAsync(toCheck.Select(x => x.SystemName))).DistinctBy(x => x.Id64).ToDictionary(x => x.Id64);

                foreach (var system in toCheck)
                {
                    if (isDisposing)
                        return;
                    if (!found.TryGetValue(system.SystemAddress, out var known))
                        continue;

                    var counts = needsCounts(system) ? await edsm.GetBodyCountsAsync(system.SystemAddress) : null;
                    update(system, counts?.Total ?? 0, counts?.Stars ?? 0, counts is { Total: > 0 } && counts.Known >= counts.Total, IsColonised(known.ControllingFaction));
                }
            }
            catch (Exception ex)
            {
                logger.Warn(ex, "EDSM could not be asked for the systems on the route");
            }
        }

        private async Task<SpanshSystem?> GetFromSpansh(ulong address)
        {
            try
            {
                return (await spanshClient.GetSystemDump(address))?.System;
            }
            catch (Exception ex)
            {
                logger.Warn(ex, "Spansh could not be asked for a system on the route");
                return null;
            }
        }

        /// <summary>Only ever adds to what is known: a source that is out of date has fewer bodies, and a colony is never undone.</summary>
        private bool SetCounts(ColonisationRouteSystemVM system, int bodies, int stars, bool built)
        {
            var changed = false;
            if (bodies > system.BodyCount)
            {
                system.BodyCount = bodies;
                changed = true;
            }
            if (stars > system.StarCount)
            {
                system.StarCount = stars;
                changed = true;
            }
            if (built && !system.Built)
            {
                system.Built = true;
                changed = true;
            }
            if (changed)
                DataChanged = true;
            return changed;
        }

        private static int GetStarCount(StarSystem system) => system.Bodies.Values.Count(x => x is not null && x.StarType != EliteJournalReader.StarType.Unknown);

        /// <summary>A system under construction has a controlling faction too, but only until its first station is finished.</summary>
        private static bool IsColonised(string? controllingFaction) => !string.IsNullOrEmpty(controllingFaction) && controllingFaction != RouteBucketSystemVM.ConstructionFaction;

        private bool unsavedWarningShown;
        /// <summary>
        /// Asks to save any unsaved changes. Views call this when they close, as another window or overlay
        /// sharing this instance can keep it alive, and by the time it is disposed no view is left to ask.
        /// </summary>
        internal void WarnIfUnsaved()
        {
            if (!DataChanged || IsBusy || unsavedWarningShown)
                return;

            unsavedWarningShown = true;
            DataChangedWarning?.Invoke(this, EventArgs.Empty);
        }

        private bool isDisposing;
        public void Dispose()
        {
            if (isDisposing)
            {
                return;
            }

            isDisposing = true;
            autoCopyRegistration.Dispose();
            store.StoreLive -= Store_StoreLive;
            sharedData.CurrentSystemChanged -= OnCurrentSystemChanged;
            sharedData.SystemUpdated -= OnSystemUpdated;
            settings.ColonisationSettings.StraightLineStarPosChanged -= ColonisationSettings_StraightLineStarPosChanged;
            settings.ColonisationSettings.StraightLineEndPosChanged -= ColonisationSettings_StraightLineEndPosChanged;

            WarnIfUnsaved();
        }

        internal bool GetEliteNavRoute(bool addToRoute)
        {
            var route = sharedData.GetNavRoute();

            return ParseEliteNavRouteActual(route, addToRoute);
        }

        internal bool ParseEliteNavRoute(string fileName, bool addToRoute)
        {
            string json = File.ReadAllText(fileName, Encoding.UTF8);

            var route = JsonConvert.DeserializeObject<NavigationRoute>(json);

            return ParseEliteNavRouteActual(route, addToRoute);
        }
        private bool ParseEliteNavRouteActual(NavigationRoute? route, bool addToRoute)
        {
            if (route == null || route.Route.Any() == false)
                return false;

            if (addToRoute)
            {
                foreach (var system in route.Route)
                {
                    var known = RouteSystems.FirstOrDefault(x => x.SystemAddress == system.SystemAddress);

                    if (known != null)
                    {
                        known.UpdateSystemDetails(system);
                        continue;
                    }

                    RouteSystems.AddItem(new(system, this));
                }

                CalcDistances();
                return true;
            }

            TargetSystem = null;
            RouteSystems.ClearCollection();
            RouteSystems.AddRange(route.Route.Select(x => new ColonisationRouteSystemVM(x, this)));
            CalcDistances();
            return true;
        }

        /// <param name="addToRoute">Otherwise it replaces the route.</param>
        internal void UseFoundRoute(FoundRouteVM route, bool addToRoute)
        {
            if (!addToRoute)
            {
                TargetSystem = null;
                SelectedSystem = null;
                RouteSystems.ClearCollection();
            }

            foreach (var hop in route.Route.Stars.Zip(route.Hops))
            {
                if (RouteSystems.Any(x => x.SystemAddress == hop.First.Address))
                    continue;
                RouteSystems.AddItem(new(new ColonisationRouteSystem()
                {
                    SystemAddress = hop.First.Address,
                    SystemName = hop.First.Name,
                    Position = new(hop.First.X, hop.First.Y, hop.First.Z),
                    StarClass = hop.Second.StarClass,
                }, this));
            }
            CalcDistances();
            DataChanged = true;
        }

        internal bool ParseSpanshRoute(string fileName, bool addToRoute)
        {
            try
            {
                string json = File.ReadAllText(fileName, Encoding.UTF8);

                var route = JsonConvert.DeserializeObject<ApiColonisationRoute>(json);

                if (route == null || route.Result == null || route.Result.Jumps == null || route.Result.Jumps.Any() == false)
                    return false;

                if (addToRoute)
                {
                    foreach (var system in route.Result.Jumps)
                    {
                        var known = RouteSystems.FirstOrDefault(x => x.SystemAddress == system.Id64);

                        if (known != null)
                        {
                            known.UpdateSystemDetails(system);
                            continue;
                        }

                        RouteSystems.AddItem(new(system, this));
                    }

                    CalcDistances();
                    return true;
                }

                TargetSystem = null;
                RouteSystems.ClearCollection();
                RouteSystems.AddRange(route.Result.Jumps.Select(x => new ColonisationRouteSystemVM(x, this)));
                CalcDistances();
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal void CalcDistances()
        {
            ColonisationRouteSystemVM? previous = null;
            double totalDistance = 0;
            double totalHopDistance = 0;
            ColonisationRouteSystemVM? lastBuilt = null;
            ColonisationRouteSystemVM? hub = RouteSystems.FirstOrDefault();
            ColonisationRouteSystemVM? start = RouteSystems.FirstOrDefault();

            int hopNumber = 1;
            foreach (var system in RouteSystems)
            {
                if (previous == null)
                {
                    previous = system;
                    totalDistance = 0;
                    system.HopNumber = 0;
                    continue;
                }

                system.Distance = previous.Position.DistanceFrom(system.Position);
                totalHopDistance += system.Distance;
                if (hub != null)
                {
                    totalDistance = hub.Position.DistanceFrom(system.Position);
                }
                system.TotalHopDistance = totalHopDistance;
                if (start != null)
                {
                    system.TotalDistanceFromStart = start.Position.DistanceFrom(system.Position);
                }
                system.TotalDistance = totalDistance;
                system.HopNumber = hopNumber;
                hopNumber++;
                previous = system;

                if (system.Hub)
                {
                    hub = system;
                    totalDistance = 0;
                    totalHopDistance = 0;
                    hopNumber = 1;
                }

                if (system.Built)
                {
                    lastBuilt = system;
                }
            }

            DataChanged = true;
            if (RouteSystems.Count == 0)
            {
                return;
            }

            lastBuilt ??= RouteSystems.FirstOrDefault();

            if (lastBuilt == null)
                return;

            SelectedSystem ??= RouteSystems.FirstOrDefault();
            TargetSystem ??= RouteSystems.LastOrDefault()?.Clone();

            if (TargetSystem != null)
            {
                TargetSystem.HopNumber = -1;
                TargetSystem.Distance = TargetSystem.Position.DistanceFrom(lastBuilt.Position);
                OnPropertyChanged(nameof(TargetSystemText));
            }
        }

        private void RemoveAfterSelected(object? obj)
        {
            if (SelectedSystem == null)
                return;

            var index = RouteSystems.IndexOf(SelectedSystem);

            if (index < 0)
                return;

            for (var i = RouteSystems.Count - 1; i > index; i--)
            {
                RouteSystems.RemoveAt(i);
            }

            DataChanged = true;
        }

        private void SetSelectedAsTarget(object? obj)
        {
            if (selectedSystem == null)
                return;

            TargetSystem = new(selectedSystem)
            {
                HopNumber = -1
            };

            CalcDistances();
            selectedSystem.Selected(RouteSystems.FirstOrDefault(), TargetSystem);
        }

        private void ToggleSelectedBuilt(object? obj)
        {
            if (SelectedSystem == null)
                return;

            SelectedSystem.Built = !SelectedSystem.Built;

            DataChanged = true;

            CalcDistances();
        }

        private void ToggleSelectedHub(object? obj)
        {
            if (SelectedSystem == null)
                return;

            SelectedSystem.Hub = !SelectedSystem.Hub;

            DataChanged = true;

            CalcDistances();
        }

        internal void DeleteSelectedSystem(object? obj)
        {
            if (SelectedSystem == null)
                return;

            RouteSystems.RemoveItem(SelectedSystem);
            SelectedSystem = null;

            CalcDistances();
        }

        private void SetClipboard(string value)
        {
            notification.SetClipboard(value);
        }

        internal void SystemDataChanged()
        {
            DataChanged = true;
        }

        private void SaveRoute(object? obj)
        {
            store.SaveColonisationRotue(RouteSystems, TargetSystem);
            DataChanged = false;
        }

        private void SelectCurrentSystem(object? obj)
        {
            var inRoute = RouteSystems.FirstOrDefault(x => x.SystemAddress == sharedData.CurrentSystem?.Address);

            if (inRoute == null)
                return;

            SelectedSystem = inRoute;
        }

        internal void ClearRoute()
        {
            RouteSystems.ClearCollection();
            SelectedSystem = null;
            TargetSystem = null;
            DataChanged = true;
        }

        private bool CanAddCurrentSystem(AddSystemToRouteEnum x)
        {
            if (sharedData.CurrentSystem == null)
                return false;

            if (RouteSystems.Any(x => x.SystemAddress == sharedData.CurrentSystem.Address))
                return false;

            switch (x)
            {
                case AddSystemToRouteEnum.AtStart:
                    break;
                case AddSystemToRouteEnum.BeforeSelected:
                    if (selectedSystem == null)
                        return false;
                    break;
                case AddSystemToRouteEnum.AfterSelected:
                    if (selectedSystem == null)
                        return false;
                    break;
                case AddSystemToRouteEnum.AtEnd:
                    break;
            }

            return true;
        }

        private void AddCurrentToRoute(AddSystemToRouteEnum route)
        {
            if (sharedData.CurrentSystem == null)
                return;

            if (RouteSystems.Any(x => x.SystemAddress == sharedData.CurrentSystem.Address))
                return;

            var newSystem = new ColonisationRouteSystemVM(
                new SystemInRoute()
                {
                    StarClass = EliteJournalReader.StarType.Unknown,
                    SystemAddress = sharedData.CurrentSystem.Address,
                    StarSystem = sharedData.CurrentSystem.Name,
                    StarPos = new() { X = sharedData.CurrentSystem.Position.X, Y = sharedData.CurrentSystem.Position.Y, Z = sharedData.CurrentSystem.Position.Z }
                }, this);

            switch (route)
            {
                case AddSystemToRouteEnum.AtStart:
                    RouteSystems.Insert(0, newSystem);
                    break;
                case AddSystemToRouteEnum.BeforeSelected:
                    if (SelectedSystem == null)
                    {
                        return;
                    }
                    var index = RouteSystems.IndexOf(SelectedSystem);
                    RouteSystems.Insert(index, newSystem);
                    break;
                case AddSystemToRouteEnum.AfterSelected:
                    if (SelectedSystem == null)
                    {
                        return;
                    }
                    var idx = RouteSystems.IndexOf(SelectedSystem);
                    RouteSystems.Insert(idx + 1, newSystem);
                    break;
                case AddSystemToRouteEnum.AtEnd:
                    RouteSystems.Add(newSystem);
                    break;
            }

            CalcDistances();
            SelectedSystem = newSystem;
            SelectedSystemChanged?.Invoke(this, newSystem);
        }

        internal bool LoadFromJson(string filename, bool addToRoute)
        {
            try
            {
                var json = File.ReadAllText(filename);
                var data = JsonConvert.DeserializeObject<ColonisationRouteSave>(json);

                if (data is null || data.RouteSystems.Count == 0)
                    return false;

                if (addToRoute)
                {
                    var systemsToAdd = data.RouteSystems.Where(x => RouteSystems.Any(y => y.SystemAddress == x.SystemAddress) == false).Select(x => new ColonisationRouteSystemVM(x, this));

                    RouteSystems.AddRange(systemsToAdd);

                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        TargetSystem = data.TargetSystem == null ? null : new(data.TargetSystem, this);
                        CalcDistances();
                    });
                    return true;
                }

                RouteSystems.ClearCollection();
                RouteSystems.AddRange(data.RouteSystems.Where(x => x.HopNumber >= 0).Select(x => new ColonisationRouteSystemVM(x, this)));

                Application.Current.Dispatcher.Invoke(() =>
                {
                    TargetSystem = data.TargetSystem == null ? null : new(data.TargetSystem, this);
                    CalcDistances();
                });
            }
            catch
            {
                return false;
            }

            return true;
        }

        internal bool SaveJson(string fileName)
        {
            var save = new ColonisationRouteSave()
            {
                RouteSystems = [.. RouteSystems.Select(x => new ColonisationRouteSystem(x))]
            };

            if (targetSystem != null)
            {
                var targetKnown = RouteSystems.FirstOrDefault(x => x.SystemAddress == targetSystem.SystemAddress);

                if (targetKnown == null)
                    save.TargetSystem = new(targetSystem);
            }

            try
            {
                var json = JsonConvert.SerializeObject(save, Formatting.Indented);
                File.WriteAllText(fileName, json);
            }
            catch
            {
                return false;
            }

            return true;
        }

        internal bool SaveCSV(string fileName)
        {
            var sb = new StringBuilder();

            sb.AppendLine("\"Hop Number\", \"Address\", \"SystemName\", \"X\", \"Y\", \"Z\", \"Bount Count\", \"Star Count\"\"Built\", \"Hub\", \"Hop Distance\", \"Total Hop Distance\", \"Dist From Hub\", \"Dist From Start\", \"Notes\"");

            foreach (var item in RouteSystems)
            {
                sb.AppendLine($"\"{item.DataBaseHopNumber}\", \"{item.SystemAddress}\", \"{item.SystemName}\", \"{item.Position.X}\", \"{item.Position.Y}\", \"{item.Position.Z}\", \"{item.BodyCount}\", \"{item.StarCount}\", \"{item.Built}\", \"{item.Hub}\", \"{item.Distance}\", \"{item.TotalHopDistance}\", \"{item.TotalDistance}\", \"{item.TotalDistanceFromStart}\", \"{item.Notes}\"");
            }

            try
            {
                File.WriteAllText(fileName, sb.ToString());
            }
            catch
            {
                return false;
            }

            return true;
        }
        #endregion

        #region Straight Line Tool
        public Position? StartPos { get => settings.ColonisationSettings.LineStart; set { settings.ColonisationSettings.LineStart = value; OnPropertyChanged(); } }
        public Position? EndPos { get => settings.ColonisationSettings.LineEnd; set { settings.ColonisationSettings.LineEnd = value; OnPropertyChanged(); } }
        private Position point500ly = new();

        private string distanceFromStart = string.Empty;
        public string DistanceFromStart { get => distanceFromStart; set { distanceFromStart = value; OnPropertyChanged(); } }

        private string distanceFrom500ly = string.Empty;
        public string DistanceFrom500ly { get => distanceFrom500ly; set { distanceFrom500ly = value; OnPropertyChanged(); } }

        private string distanceFromStraightLine = string.Empty;
        public string DistanceFromStraightLine { get => distanceFromStraightLine; set { distanceFromStraightLine = value; OnPropertyChanged(); } }

        private string directionsToStraightLine = string.Empty;
        public string DirectionsToStraightLine { get => directionsToStraightLine; set { directionsToStraightLine = value; OnPropertyChanged(); } }

        public ICommand SetStartAsSelectedCommand { get; }
        public ICommand SetStartAsCurrentCommand { get; }
        public ICommand SetEndAsSelectedCommand { get; }
        public ICommand SetEndAsCurrentCommand { get; }
        public ICommand SetEndAsTargetCommand { get; }
        public bool SharedIsLive => store.IsLive;
        public ODEventHandler<bool> SharedInstanceLive { get; } = new();

        private void SetStartAsSelected(object? obj)
        {
            if (selectedSystem == null)
                return;

            settings.ColonisationSettings.LineStart = selectedSystem.Position.Position;
        }

        private void SetStartAsCurrent(object? obj)
        {
            if (sharedData.CurrentSystem == null)
                return;

            settings.ColonisationSettings.LineStart = sharedData.CurrentSystem.Position;
        }

        private void SetEndAsSelected(object? obj)
        {
            if (selectedSystem == null)
                return;

            settings.ColonisationSettings.LineEnd = selectedSystem.Position.Position;
        }

        private void SetEndAsCurrent(object? obj)
        {
            if (sharedData.CurrentSystem == null)
                return;

            settings.ColonisationSettings.LineEnd = sharedData.CurrentSystem.Position;
        }

        private void SetEndAsTargetSystem(object? obj)
        {
            if (TargetSystem == null)
                return;

            settings.ColonisationSettings.LineEnd = TargetSystem.Position.Position;
        }

        private void CalcLineValues()
        {
            if (StartPos == null || EndPos == null || sharedData.CurrentSystem == null)
            {
                DistanceFromStart = string.Empty;
                DistanceFrom500ly = string.Empty;
                DistanceFromStraightLine = string.Empty;
                DirectionsToStraightLine = string.Empty;
                return;
            }

            point500ly = Position.GetPointAtDistance(StartPos, EndPos, 500);
            var nearestPointOnline = Position.GetClosestPointOnLineSegment(StartPos, EndPos, sharedData.CurrentSystem.Position);

            DistanceFromStart = $"{Position.Distance(sharedData.CurrentSystem.Position, StartPos):N2} ly";
            DistanceFrom500ly = $"{Position.Distance(sharedData.CurrentSystem.Position, point500ly):N2} ly";
            DistanceFromStraightLine = $"{Position.Distance(sharedData.CurrentSystem.Position, nearestPointOnline):N2} ly";
            DirectionsToStraightLine = $"{DirectionText(nearestPointOnline.X, sharedData.CurrentSystem.Position.X, Loc.Get("Left"), Loc.Get("Right"))} | {DirectionText(nearestPointOnline.Y, sharedData.CurrentSystem.Position.Y, Loc.Get("Down"), Loc.Get("Up"))} | {DirectionText(nearestPointOnline.Z, sharedData.CurrentSystem.Position.Z, Loc.Get("Back"), Loc.Get("Forward"))}";
        }

        private static string DirectionText(double current, double point, string lessText, string moreText)
        {
            var dist = Math.Abs(point - current);
            if (current > point)
                return $"{moreText} {dist:N2} ly";

            if (current < point)
                return $"{lessText} {dist:N2} ly";

            return "---";
        }
        #endregion

        private void ApplyRouteFilter()
        {
            var currentSelction = selectedSystem;
            ICollectionView view = CollectionViewSource.GetDefaultView(RouteSystems);

            var lastCompleteHub = RouteSystems.LastOrDefault(x => x.Hub && x.Built);

            var index = FilterBeforeLastCompletedHub ?
                lastCompleteHub != null ? RouteSystems.IndexOf(lastCompleteHub) : 0
                : 0;

            view.Filter = routeSystem =>
            {
                if (routeSystem is not ColonisationRouteSystemVM vm)
                    return false;

                return RouteSystems.IndexOf(vm) >= index;
            };

            view.Refresh();

            if (currentSelction != null && !view.Cast<ColonisationRouteSystemVM>().Contains(currentSelction))
            {
                SelectedSystem = view.Cast<ColonisationRouteSystemVM>().FirstOrDefault();
                return;
            }

            if (selectedSystem != null)
                SelectedSystemChanged.Invoke(this, selectedSystem);
        }

        public override string ToString()
        {
            return Loc.Get("Colonisation Route Planner");
        }
    }
}