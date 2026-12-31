using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.Interfaces;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODMVVM.Commands;
using ODMVVM.Extensions;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace ODEliteTracker.ViewModels
{
    public sealed class ExplorationViewModel : ODViewModel, IContainerUser
    {
        public override string ToString()
        {
            return Loc.Get("Exploration Tracker");
        }

        private readonly ISharedInstancePool pool;
        private readonly SharedDataStore sharedData;
        private readonly SettingsStore settings;
        private readonly NotificationService notificationService;
        private readonly InstanceLease<ExplorationViewContainer> explorationViewContainerLease;
        private readonly ExplorationViewContainer explorationViewContainer;
        private readonly InstanceLease<ExoBioCheckListContainer> exoCheckListLease;
        private InstanceLease<BoxelMapContainer>? boxelMapContainerLease;
        private InstanceLease<ExplorationStatisticsContainer>? statisticsContainerLease;
        private readonly ExoBioCheckListContainer exoCheckList;
        private readonly InstanceLease<BookmarkManagerViewModel> bookmarkManagerLease;
        private readonly BookmarkManagerViewModel bookmarkManagerViewModel;
        public override bool IsLive => sharedData.IsLive;
        public ExplorationViewContainer ExplorationViewContainer => explorationViewContainer;
        /// <summary>
        /// Null until the Boxel Map tab is opened. The pool shares it with any other window showing the map.
        /// </summary>
        public BoxelMapContainer? BoxelMapContainer => boxelMapContainerLease?.Instance;
        /// <summary>Null until the Statistics tab is opened.</summary>
        public ExplorationStatisticsContainer? StatisticsContainer => statisticsContainerLease?.Instance;
        public BookmarkManagerViewModel BookmarkManagerViewModel => bookmarkManagerViewModel;
        public ICommand SetBodyFilterOptionsCommand { get; }
        public ICommand SetBodyNotificationsCommand { get; }
        public ICommand SetExoNotificationsCommand { get; }
        public ICommand AddIgnoredSystemCommand { get; }
        public ICommand RestoreIgnoredSystemCommand { get; }
        public ExoBioCheckListContainer ExoBioCheckListContainer => exoCheckList;
        /// <summary>Goes to a species in the codex tab</summary>
        public ICommand OpenCodexCommand { get; }
        /// <summary>Returns to the tab the species was clicked in</summary>
        public ICommand CodexBackCommand { get; }
        public ExplorationViewModel(SharedDataStore sharedData,
                                    SettingsStore settings,
                                    NotificationService notificationService,
                                    ISharedInstancePool pool)
        {
            this.pool = pool;
            this.sharedData = sharedData;
            this.settings = settings;
            this.notificationService = notificationService;
            explorationViewContainerLease = pool.Acquire<ExplorationViewContainer>();
            explorationViewContainer = explorationViewContainerLease.Instance;
            exoCheckListLease = pool.Acquire<ExoBioCheckListContainer>();
            exoCheckList = exoCheckListLease.Instance;

            bookmarkManagerLease = pool.Acquire<BookmarkManagerViewModel>();
            bookmarkManagerViewModel = bookmarkManagerLease.Instance;
            this.sharedData.StoreLive.Subscribe(OnStoreLive);
            this.sharedData.OnBioDataSold.Subscribe(OnBioSold);
            this.sharedData.CartoDataSold.Subscribe(OnCartoDataSold);

            if (sharedData.IsLive)
            {
                OnStoreLive(null, true);
            }

            SetBodyFilterOptionsCommand = new ODRelayCommand<BodyFilterOptions>(SetBodyFilterOptions);
            SetBodyNotificationsCommand = new ODRelayCommand<BodyNotification>(SetBodyNotifications);
            SetExoNotificationsCommand = new ODRelayCommand<ExoNotificationOptions>(SetExoNotifications);

            OpenCodexCommand = new ODRelayCommand<string>(OpenCodex);
            CodexBackCommand = new ODRelayCommand(_ => GoBackFromCodex());

            AddIgnoredSystemCommand = new ODRelayCommand<StarSystemVM>(AddIgnoredSystem, system => system != null);
            RestoreIgnoredSystemCommand = new ODRelayCommand<IgnoredSystemVM>(RestoreIgnoredSystem, system => system != null);
        }

        public override void Dispose()
        {
            disposed = true;
            sharedData.StoreLive.Unsubscribe(OnStoreLive);
            sharedData.OnBioDataSold.Unsubscribe(OnBioSold);
            sharedData.CartoDataSold.Unsubscribe(OnCartoDataSold);
            explorationViewContainerLease.Dispose();
            exoCheckListLease.Dispose();
            bookmarkManagerLease.Dispose();
            boxelMapContainerLease?.Dispose();
            statisticsContainerLease?.Dispose();
        }

        private void OnCartoDataSold(object? sender, EventArgs e)
        {
            if (!cartoLoaded)
                return;
            PopulateUnsold();
            PopulateSold();
        }

        private void OnBioSold(object? sender, EventArgs e)
        {
            if (exoLoaded)
                PopulateExoSystems();
        }

        private void OnStoreLive(object? sender, bool e)
        {
            if (e)
            {
                explorationViewContainer.Initialise();
                cartoLoaded = false;
                exoLoaded = false;
                LoadSelectedTab();

                //Copying the next system works from any tab, so the map has to be running for it
                if (settings.BoxelMapSettings.AutoCopyMode != AutoCopyMode.None)
                    Application.Current.Dispatcher.InvokeAsync(LoadBoxelMap, DispatcherPriority.ApplicationIdle);
            }
        }

        private bool disposed;
        private bool cartoLoaded;
        private bool exoLoaded;

        /// <summary>
        /// The data tabs hold every system scanned and the boxel map does its own searching, so they wait until they are needed
        /// </summary>
        private void LoadSelectedTab()
        {
            if (!sharedData.IsLive)
                return;

            switch (SelectedTab)
            {
                case ExplorationSelectedTab.CartoData when !cartoLoaded:
                    cartoLoaded = true;
                    PopulateUnsold();
                    PopulateSold();
                    PopulateLost();
                    PopulatedIgnored();
                    break;
                case ExplorationSelectedTab.ExoData when !exoLoaded:
                    exoLoaded = true;
                    PopulateExoSystems();
                    break;
                case ExplorationSelectedTab.BoxelMap2D:
                    LoadBoxelMap();
                    break;
                case ExplorationSelectedTab.Statistics:
                    LoadStatistics();
                    break;
            }
        }

        private void LoadBoxelMap()
        {
            if (disposed || boxelMapContainerLease != null)
                return;

            boxelMapContainerLease = pool.Acquire<BoxelMapContainer>();
            OnPropertyChanged(nameof(BoxelMapContainer));
        }

        private void LoadStatistics()
        {
            if (disposed || statisticsContainerLease != null)
                return;

            statisticsContainerLease = pool.Acquire<ExplorationStatisticsContainer>();
            OnPropertyChanged(nameof(StatisticsContainer));
        }

        private void SetBodyNotifications(BodyNotification notification)
        {
            if ((BodyNoticiations & notification) == notification)
            {
                BodyNoticiations &= ~notification;
                return;
            }
            BodyNoticiations |= notification;
        }

        private void SetExoNotifications(ExoNotificationOptions options)
        {
            if ((ExoNotificationOptions & options) == options)
            {
                ExoNotificationOptions &= ~options;
                return;
            }
            ExoNotificationOptions |= options;
        }

        private void SetBodyFilterOptions(BodyFilterOptions options)
        {
            if ((BodyFilters & options) == options)
            {
                BodyFilters &= ~options;
                return;
            }
            BodyFilters |= options;
        }

        public ObservableCollection<StarSystemVM> UnsoldCarto { get; set; } = [];
        private StarSystemVM? selectedUnsoldSystem;
        public StarSystemVM? SelectedUnsoldSystem
        {
            get
            {
                selectedUnsoldSystem ??= UnsoldCarto.FirstOrDefault();
                return selectedUnsoldSystem;
            }
            set
            {
                selectedUnsoldSystem = value;
                OnPropertyChanged(nameof(SelectedUnsoldSystem));
            }
        }

        public ObservableCollection<StarSystemVM> SoldCarto { get; set; } = [];
        private StarSystemVM? selectedSoldSystem;
        public StarSystemVM? SelectedSoldSystem
        {
            get
            {
                selectedSoldSystem ??= SoldCarto.FirstOrDefault();
                return selectedSoldSystem;
            }
            set
            {
                selectedSoldSystem = value;
                OnPropertyChanged(nameof(SelectedSoldSystem));
            }
        }

        public ObservableCollection<StarSystemVM> LostCarto { get; set; } = [];
        private StarSystemVM? selectedLostSystem;
        public StarSystemVM? SelectedLostSystem
        {
            get
            {
                selectedLostSystem ??= LostCarto.FirstOrDefault();
                return selectedLostSystem;
            }
            set
            {
                selectedLostSystem = value;
                OnPropertyChanged(nameof(SelectedLostSystem));
            }
        }

        public ObservableCollection<StarSystemVM> ExoSystems { get; set; } = [];

        public Predicate<object> UnsoldExoFilter => obj =>
        {
            if (obj is not StarSystemVM vm)
                return false;

            return vm.HasUnsoldExo;
        };

        public Predicate<object> SoldExoFilter => obj =>
        {
            if (obj is not StarSystemVM vm)
                return false;

            return vm.StarSystem.HasSoldExo;
        };

        public Predicate<object> SoldExoBodiesFilter => obj =>
        {
            if (obj is not SystemBodyVM vm)
                return false;

            return vm.Body.HasSoldExo;
        };

        public Predicate<object> SoldExoOrganicFilter => obj =>
        {
            if (obj is not OrganicScanItemViewModel vm)
                return false;

            return vm.Item.DataState >= DataState.SoldFSS;
        };

        public Predicate<object> LostExoFilter => obj =>
        {
            if (obj is not StarSystemVM vm)
                return false;

            return vm.StarSystem.HasLostExo;
        };

        public Predicate<object> LostExoBodiesFilter => obj =>
        {
            if (obj is not SystemBodyVM vm)
                return false;

            return vm.Body.HasLostExo;
        };

        public Predicate<object> LostExoOrganicFilter => obj =>
        {
            if (obj is not OrganicScanItemViewModel vm)
                return false;

            return vm.Item.DataState == DataState.Lost;
        };

        public ObservableCollection<IgnoredSystemVM> IgnoredSystems { get; set; } = [];

        public ExplorationSelectedTab SelectedTab
        {
            get => settings.ExplorationViewSettings.SelectedTab;
            set
            {
                if (settings.ExplorationViewSettings.SelectedTab == ExplorationSelectedTab.ExoOptions)
                {
                    explorationViewContainer.CurrentSystem?.RefreshBios();
                }
                settings.ExplorationViewSettings.SelectedTab = value;
                ForgetCodexBack();
                OnPropertyChanged(nameof(SelectedTab));
                LoadSelectedTab();
            }
        }
        public ExplorationViewSettings ViewSettings => explorationViewContainer.ViewSettings;
        public GridSize GridSize => explorationViewContainer.GridSize;
        public GridSize CartoDataGridSize => explorationViewContainer.CartoDataGridSize;
        public GridSize ExoDataGridSize => explorationViewContainer.ExoDataGridSize;
        public BodyInfoDisplay BodyDisplayOptions => explorationViewContainer.BodyDisplayOptions;
        public BodySortCategory BodySortCategory
        {
            get => ViewSettings.BodySortingOptions;
            set => ViewSettings.BodySortingOptions = value;
        }

        public ListSortDirection SortDirection
        {
            get => ViewSettings.SortDirection;
            set => ViewSettings.SortDirection = value;
        }

        public bool ExcludeStarsFromRoute
        {
            get => ViewSettings.ExcludeStarsFromSorting;
            set => ViewSettings.ExcludeStarsFromSorting = value;
        }

        public bool ExcludeNonBodies
        {
            get => ViewSettings.ExcludeNonBodies;
            set => ViewSettings.ExcludeNonBodies = value;
        }


        public Temperature Temperature
        {
            get => ViewSettings.TemperatureDisplay;
            set
            {
                ViewSettings.TemperatureDisplay = value;
                explorationViewContainer.SelectedBody?.UpdateUnits();
                exoCheckList.Codex?.Refresh();
                OnPropertyChanged(nameof(Temperature));
            }
        }

        public Dictionary<Distance, string> ExoDistance { get; } = new()
        {
            { Distance.Miles , Loc.Get("Feet") },
            { Distance.Kilometres, Loc.Get("Meters") }
        };

        public Distance Distance
        {
            get => ViewSettings.DistanceUnit;
            set
            {
                ViewSettings.DistanceUnit = value;
                explorationViewContainer.SelectedBody?.UpdateUnits();
                exoCheckList.Codex?.Refresh();
                OnPropertyChanged(nameof(Distance));
            }
        }

        public Pressure Pressure
        {
            get => ViewSettings.PressureUnit;
            set
            {
                ViewSettings.PressureUnit = value;
                explorationViewContainer.SelectedBody?.UpdateUnits();
                exoCheckList.Codex?.Refresh();
                OnPropertyChanged(nameof(Pressure));
            }
        }

        public ulong WorthMappingValue
        {
            get => ViewSettings.WorthMappingValue;
            set
            {
                ViewSettings.WorthMappingValue = value;
                OnPropertyChanged(nameof(WorthMappingValue));
            }
        }
        public BodyFilterOptions BodyFilters
        {
            get => ViewSettings.BodyFilters;
            set
            {
                ViewSettings.BodyFilters = value;
                OnPropertyChanged(nameof(BodyFilters));
            }
        }

        public BodyNotification BodyNoticiations
        {
            get => ViewSettings.BodyNotificationOptions.BodyNotifications;
            set
            {
                ViewSettings.BodyNotificationOptions.BodyNotifications = value;
                OnPropertyChanged(nameof(BodyNoticiations));
            }
        }

        public int CartoDataSelectedTab
        {
            get => ViewSettings.CartoDataSelectedTab;
            set
            {
                ViewSettings.CartoDataSelectedTab = value;
                OnPropertyChanged(nameof(CartoDataSelectedTab));
            }
        }

        public int ExoDataSelectedTab
        {
            get => ViewSettings.ExoDtaSelectedTab;
            set
            {
                ViewSettings.ExoDtaSelectedTab = value;
                ForgetCodexBack();
                OnPropertyChanged(nameof(ExoDataSelectedTab));
            }
        }

        private const int CodexTab = 4;
        private (ExplorationSelectedTab Tab, int ExoTab)? codexBack;
        public bool CanGoBackFromCodex => codexBack is not null;

        private void OpenCodex(string? codex)
        {
            if (exoCheckList.Codex?.Open(codex) != true)
                return;

            var from = (SelectedTab, ExoDataSelectedTab);
            ExoDataSelectedTab = CodexTab;
            SelectedTab = ExplorationSelectedTab.ExoData;
            codexBack = from;
            OnPropertyChanged(nameof(CanGoBackFromCodex));
        }

        private void GoBackFromCodex()
        {
            if (codexBack is not { } from)
                return;

            ExoDataSelectedTab = from.ExoTab;
            SelectedTab = from.Tab;
        }

        private void ForgetCodexBack()
        {
            if (codexBack is null)
                return;
            codexBack = null;
            OnPropertyChanged(nameof(CanGoBackFromCodex));
        }

        public bool FilterUnconfirmedExo
        {
            get => settings.ExoViewSettings.FilterUnconfirmed;
            set
            {
                settings.ExoViewSettings.FilterUnconfirmed = value;
                OnPropertyChanged(nameof(FilterUnconfirmedExo));
            }
        }

        public bool ShowBaseExoValues
        {
            get => settings.ExoViewSettings.ShowBaseValues;
            set
            {
                settings.SetShowBaseExoValues(value);
                OnPropertyChanged(nameof(ShowBaseExoValues));
                //A pop out can be showing them while the options are open
                explorationViewContainer.CurrentSystem?.RefreshBios();
            }
        }

        public int ExoValuableBodyValue
        {
            get => settings.ExoViewSettings.ExoValuableBodyValue;
            set
            {
                settings.ExoViewSettings.ExoValuableBodyValue = value;
                OnPropertyChanged(nameof(ExoValuableBodyValue));
            }
        }

        public int MinExoBioValue
        {
            get => settings.ExoViewSettings.MinBioValue;
            set
            {
                settings.ExoViewSettings.MinBioValue = value;
                OnPropertyChanged(nameof(MinExoBioValue));
            }
        }

        public ExoNotificationOptions ExoNotificationOptions
        {
            get => settings.ExoViewSettings.NotificationOptions;
            set
            {
                settings.ExoViewSettings.NotificationOptions = value;
                OnPropertyChanged(nameof(ExoNotificationOptions));
            }
        }

        private void PopulateUnsold()
        {
            List<StarSystemVM> unsold = [.. sharedData.GetUnsoldCartoSystems()
                                                            .Where(x => x.HasBodyScansAfterDate(ViewSettings.IgnoredCartoDate))
                                                            .OrderBy(x => x.Name, StringComparer.InvariantCultureIgnoreCase)
                                                            .Select(x => new StarSystemVM(x, settings, false))];

            UnsoldCarto.ClearCollection();
            UnsoldCarto.AddRange(unsold);
            SelectedUnsoldSystem = UnsoldCarto.FirstOrDefault();
        }

        private void PopulateSold()
        {
            List<StarSystemVM> sold = [.. sharedData.GetSoldCartoSystems()
                                                            .OrderBy(x => x.Name, StringComparer.InvariantCultureIgnoreCase)
                                                            .Select(x => new StarSystemVM(x, settings, false))];

            SoldCarto.ClearCollection();
            SoldCarto.AddRange(sold);
            SelectedSoldSystem = SoldCarto.FirstOrDefault();
        }

        private void PopulateLost()
        {
            List<StarSystemVM> lost = [.. sharedData.GetLostCartoSystems()
                                                            .OrderBy(x => x.Name, StringComparer.InvariantCultureIgnoreCase)
                                                            .Select(x => new StarSystemVM(x, settings, false))];

            LostCarto.ClearCollection();
            LostCarto.AddRange(lost);
            SelectedLostSystem = LostCarto.FirstOrDefault();
        }

        private void PopulatedIgnored()
        {
            List<IgnoredSystemVM> ignored = [.. sharedData.GetIgnoredSystems().OrderBy(x => x.Name).Select(x => new IgnoredSystemVM(x))];

            IgnoredSystems.ClearCollection();
            IgnoredSystems.AddRange(ignored);
        }

        private void PopulateExoSystems()
        {
            List<StarSystemVM> systems = [.. sharedData.GetSystemsWithExoData().OrderBy(x => x.Name).Select(x => new StarSystemVM(x, settings, false))];

            ExoSystems.ClearCollection();
            ExoSystems.AddRange(systems);
        }
        private void AddIgnoredSystem(StarSystemVM vM)
        {
            var added = sharedData.AddIngoredCartoSystem(vM);

            if (!added)
                return;

            PopulatedIgnored();
            PopulateUnsold();
            explorationViewContainer.SetCartoBaseValue();

        }

        private void RestoreIgnoredSystem(IgnoredSystemVM vM)
        {
            var removed = sharedData.RemoveIgnoredCartoSystem(vM);

            if (!removed)
                return;

            IgnoredSystems.RemoveItem(vM);
            PopulateUnsold();
            explorationViewContainer.SetCartoBaseValue();
        }

        internal void ShowClipboardNotificaitonWithoutCopy(string text)
        {
            notificationService.ShowBasicNotification(new(Loc.Get("Clipboard"), [text, Loc.Get("Copied To Clipboard")], Models.Settings.NotificationOptions.CopyToClipboard));
        }

        internal void SetIgnoredCartoDate(DateTime dateTime)
        {
            explorationViewContainer.ViewSettings.IgnoredCartoDate = dateTime;
            explorationViewContainer.SetCartoBaseValue();
            PopulateUnsold();
        }

        internal void SetIgnoredExoDate(DateTime dateTime)
        {
            settings.ExoViewSettings.IgnoredExoDate = dateTime;
            explorationViewContainer.SetExoBaseValue();
            PopulateExoSystems();
        }
    }
}