using Microsoft.EntityFrameworkCore.Storage;
using ODEliteTracker.Helpers;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Ship;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Commands;
using ODMVVM.Events;
using ODMVVM.Extensions;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace ODEliteTracker.ViewModels
{
    public sealed class MainViewModel : ODViewModel
    {
        public override string ToString()
        {
            return "Main View";
        }

        public MainViewModel(NavigationService oDNavigationService,
                                      IManageJournalEvents journalManager,
                                      SharedDataStore sharedDataStore,
                                      NotificationService notificationService,
                                      FleetCarrierDataStore carrierDataStore,
                                      SpanshRouteStore spanshCsv,
                                      IODDatabaseProvider databaseProvider,
                                      ExplorationCodexStore explorationCodexStore,
                                      SettingsStore settings,
                                      TickDataStore tickDataStore,
                                      PopOutService popOutService,
                                      AdditionalWindowService additionalWindowService)
        {
            navigationService = oDNavigationService;
            navigationService.ButtonAdded += NavigationService_ButtonAdded;
            navigationService.ButtonRemoved += NavigationService_ButtonRemoved;
            navigationService.CurrentViewLive += NavigationService_CurrentViewLive;

            this.journalManager = journalManager;
            this.sharedData = sharedDataStore;
            this.notificationService = notificationService;
            this.spanshCsv = spanshCsv;
            this.databaseProvider = databaseProvider;
            this.explorationCodexStore = explorationCodexStore;
            this.settings = settings;
            this.tickDataStore = tickDataStore;
            this.carrierDataStore = carrierDataStore;
            this.popOutService = popOutService;
            this.additionalWindowService = additionalWindowService;
            this.sharedData.StoreLive += OnStoreLive;
            this.sharedData.CurrentSystemChanged += OnCurrentSystemChanged;
            this.sharedData.CurrentBody_StationChanged += OnCurrentBody_StationChanged;
            this.sharedData.ShipChangedEvent += OnCurrentShipChanged;

            ((JournalManager)this.journalManager).CommandersUpdated += OnCommandersUpdated;
            ((JournalManager)this.journalManager).ManagerLive += JournalManagerLive;
        
            ResetWindowPositionCommand = new ODRelayCommand(OnResetWindow);
            RefreshCommanderCommand = new ODRelayCommand(OnRefreshCommander);
            OpenSystemCommand = new ODRelayCommand(OnOpenSystem);
            OpenStationCommand = new ODRelayCommand(OnOpenStationCommand);
            OpenShipyardCommand = new ODRelayCommand(OnOpenShipyardCommand);
            OpenSystemFromEnumCommand = new ODRelayCommand<SystemWebSite>(OpenSystemFromEnum);
            OpenStationFromEnumCommand = new ODRelayCommand<SystemWebSite>(OpenStationFromEnum);
            OpenShipyardFromEnumCommand = new ODRelayCommand<ShipyardWebSite>(OpenShipyardFromEnum);
            CopyToClipboardCommand = new ODRelayCommand<string?>(CopyToClipboard);
        } 

        public override bool IsLive => true;
        private readonly NavigationService navigationService;
        private readonly IManageJournalEvents journalManager;
        private readonly SharedDataStore sharedData;
        private readonly NotificationService notificationService;       
        private readonly SpanshRouteStore spanshCsv;
        private readonly IODDatabaseProvider databaseProvider;
        private readonly ExplorationCodexStore explorationCodexStore;
        private readonly SettingsStore settings;
        private readonly TickDataStore tickDataStore;
        private readonly FleetCarrierDataStore carrierDataStore;
        private readonly PopOutService popOutService;
        private readonly AdditionalWindowService additionalWindowService;
        public ODEventHandler WindowPositionReset = new();
        internal JournalManager JournalManager => (JournalManager)journalManager;
        public static string Title => $"Elite Tracker v{App.AppVersion}";

        public ObservableCollection<JournalCommanderVM> JournalCommanders { get; set; } = [];

        private JournalCommanderVM? selectedCommander;
        public JournalCommanderVM? SelectedCommander
        {
            get => selectedCommander;
            set
            {
                if (value == selectedCommander)
                    return;
                var currentId = selectedCommander?.Id ?? 0;
                selectedCommander = value;
                if (UiEnabled && selectedCommander != null && selectedCommander.Id != settings.SelectedCommanderID)
                {
                    popOutService.CloseViews(currentId);
                    additionalWindowService.CloseWindows();
                    settings.SelectedCommanderID = selectedCommander.Id;
                    _ = ChangeCommander();
                }

                OnPropertyChanged(nameof(SelectedCommander));
            }
        }

        public ODWindowPosition WindowPosition
        {
            get => settings.MainWindowPosition;
            set
            {
                settings.MainWindowPosition = value;
                OnPropertyChanged(nameof(WindowPosition));
            }
        }

        private bool uiEnabled;
        public bool UiEnabled
        {
            get => uiEnabled;
            set
            {
                if (uiEnabled == value) return;
                uiEnabled = value;
                OnPropertyChanged(nameof(UiEnabled));
            }
        }
        private string statusNotice = "Reading Logs...";
        public string CurrentSystemName
        {
            get
            {
                return UiEnabled ? sharedData.CurrentSystem?.Name ?? string.Empty : statusNotice;
            }
        }

        public string CurrentBody_Station
        {
            get
            {
                return UiEnabled ? sharedData.CurrentBody_Station ?? string.Empty : string.Empty;
            }
        }

        public string CurrentShipName
        {
            get
            {
                return UiEnabled ? sharedData.CurrentShipInfo?.Name ?? string.Empty : string.Empty;
            }
        }

        public string CurrentRegion
        {
            get
            {
                if (!UiEnabled)
                    return string.Empty;

                return Services.GalacticRegion.RegionMap.GetRegionName(sharedData.CurrentSystem);
            }
        }

        public double UiScale
        {
            get => settings.UiScale;
            set
            {
                if (settings.UiScale == value)
                    return;
                settings.UiScale = value;
                OnPropertyChanged(nameof(UiScale));
            }
        }

        public ICommand ResetWindowPositionCommand { get; }
        public ICommand RefreshCommanderCommand { get; }
        public ICommand OpenSystemCommand { get; }
        public ICommand OpenStationCommand { get; }
        public ICommand OpenStationFromEnumCommand { get; }
        public ICommand OpenShipyardCommand { get; }
        public ICommand OpenShipyardFromEnumCommand { get; }
        public ICommand OpenSystemFromEnumCommand { get; }
        public ICommand CopyToClipboardCommand { get; }

        private void OnOpenShipyardCommand(object? obj)
        {
            OpenShipyardFromEnum(settings.StatusBarSettings.ShipyardPreference);
        }

        private void OpenShipyardFromEnum(ShipyardWebSite site)
        {
            if (sharedData.CurrentShipInfo == null)
                return;
            sharedData.CurrentShipInfo.OpenShipyard(site);
        }

        private void OnOpenStationCommand(object? obj)
        {
            OpenStationFromEnum(settings.StatusBarSettings.StationBodyPreference);
        }

        private void OpenStationFromEnum(SystemWebSite site)
        {
            if (sharedData.CurrentSystem == null || sharedData.CurrentBody_Station == null)
                return;

            if (sharedData.CurrentStation != null)
            {
                switch (site)
                {
                    case Models.SystemWebSite.Inara:
                        ODMVVM.Helpers.OperatingSystem.OpenInaraStation(sharedData.CurrentSystem.Name, sharedData.CurrentStation.StationName);
                        break;
                    case Models.SystemWebSite.Spansh:
                        ODMVVM.Helpers.OperatingSystem.OpenUrl($"https://spansh.co.uk/station/{sharedData.CurrentStation.MarketID}");
                        break;
                }
                return;
            }

            if (sharedData.CurrentBody == null)
                return;

            switch (site)
            {
                case Models.SystemWebSite.Inara:
                    ODMVVM.Helpers.OperatingSystem.OpenUrl($"https://inara.cz/galaxy-starsystem/?search={sharedData.CurrentSystem.Name.Replace(' ', '+')}");
                    break;
                case Models.SystemWebSite.Spansh:
                    ODMVVM.Helpers.OperatingSystem.OpenUrl($"https://spansh.co.uk/body/{sharedData.CurrentSystem.Address | ((ulong)sharedData.CurrentBody.BodyId) << 55}");
                    break;
            }
        }
        private void OnOpenSystem(object? obj)
        {
            OpenSystemFromEnum(settings.StatusBarSettings.SystemSitePreference);
        }

        private void OpenSystemFromEnum(SystemWebSite site)
        {
            if (sharedData.CurrentSystem == null)
                return;

            StarSystemHelpers.OpenSystemPage(site, sharedData.CurrentSystem);           
        }

        private void CopyToClipboard(string? value)
        {
            notificationService.SetClipboard(value);
        }

        public async Task UpdateCommanders()
        {
            if (journalManager is JournalManager manager)
            {
                await manager.UpdateCommanders();
                var cmdrs = manager.Commanders.Select(x => new JournalCommanderVM(x));

                JournalCommanders.ClearCollection();
                JournalCommanders.AddRange(cmdrs.Where(x => x.MigratedTo < 0));
                SelectedCommander = JournalCommanders.FirstOrDefault(x => x.Id == settings.SelectedCommanderID);
                OnPropertyChanged(nameof(JournalCommanders));
                OnPropertyChanged(nameof(SelectedCommander));
                await Task.Delay(500);
                await ChangeCommander().ConfigureAwait(true);
            }
        }
        private void OnResetWindow(object? obj)
        {            
            ODWindowPosition.ResetWindowPosition(WindowPosition);
            WindowPositionReset?.Invoke(this, EventArgs.Empty);
        }

        private void OnRefreshCommander(object? obj)
        {
            _ = ChangeCommander();
        }

        //When switching commanders the manager will be live after all the views have loaded
        //So we listen to both and only enable the ui is both are live
        private void JournalManagerLive(object? sender, bool e)
        {
            navigationService.CanChangeViews = e;
            if (navigationService.CurrentView?.IsLive is bool v && !v)
            {
                return;
            }

            UiEnabled = e;
            OnPropertyChanged(nameof(CurrentSystemName));
            OnPropertyChanged(nameof(CurrentBody_Station));
            OnPropertyChanged(nameof(CurrentShipName));
            OnPropertyChanged(nameof(CurrentRegion));
        }
        private void NavigationService_CurrentViewLive(object? sender, bool e)
        {
            if (!journalManager.IsLive)
            {
                return;
            }
            
            UiEnabled = e;
            OnPropertyChanged(nameof(CurrentSystemName));
            OnPropertyChanged(nameof(CurrentBody_Station));
            OnPropertyChanged(nameof(CurrentShipName));
            OnPropertyChanged(nameof(CurrentRegion));
        }
        private void NavigationService_ButtonRemoved(object? sender, ODMVVM.Navigation.Controls.ODNavigationButton e)
        {
            settings.MenuButtons.Remove(e.TargetView);
        }

        private void NavigationService_ButtonAdded(object? sender, ODMVVM.Navigation.Controls.ODNavigationButton e)
        {
            if (settings.MenuButtons.Contains(e.TargetView) == false)
            {
                settings.MenuButtons.Add(e.TargetView);
            }
        }
        public async Task Initialise(Window window)
        {
            UiEnabled = false;
            notificationService.Initialise(window);
            navigationService.AddButtons(settings.MenuButtons);
            navigationService.SwitchToLoadingAndReleaseInstance();
            await tickDataStore.Initialise().ConfigureAwait(true);
            if (navigationService.CurrentView is LoadingViewModel)
            {
                var started = await journalManager.Initialise().ConfigureAwait(true);

                if (started == false)
                {
                    await Task.Delay(3000);                   
                    navigationService.CanChangeViews = true;
                    navigationService.NavigateTo<SettingsViewModel>();
                    UiEnabled = true;
                }
                return;
            }
            UiEnabled = true;
        }

        public async Task ChangeCommander()
        {
            UiEnabled = false;
            OnPropertyChanged(nameof(CurrentSystemName));
            navigationService.SwitchToLoadingAndReleaseInstance();
            await Task.Run(journalManager.ChangeCommander).ConfigureAwait(true);
            OnPropertyChanged(nameof(CurrentSystemName));
            OnPropertyChanged(nameof(CurrentBody_Station));
        }

        private void OnStoreLive(object? sender, bool e)
        {
            if (e && journalManager is JournalManager manager)
            {              
                Application.Current.Dispatcher.InvokeAsync(() => 
                {
                    
                    var cmdrs = manager.Commanders.Select(x => new JournalCommanderVM(x));

                    JournalCommanders.ClearCollection();
                    JournalCommanders.AddRange(cmdrs.Where(x => x.MigratedTo < 0));
                    SelectedCommander = JournalCommanders.FirstOrDefault(x => x.Id == settings.SelectedCommanderID);
                    popOutService.OpenSavedViews(settings.SelectedCommanderID);
                    OnPropertyChanged(nameof(JournalCommanders));
                    OnPropertyChanged(nameof(SelectedCommander));
                    OnPropertyChanged(nameof(CurrentSystemName));
                    OnPropertyChanged(nameof(CurrentBody_Station));
                    OnPropertyChanged(nameof(CurrentRegion));
                    OnPropertyChanged(nameof(CurrentShipName));
                    OnPropertyChanged(nameof(CurrentRegion));
                    OnPropertyChanged(nameof(CurrentSystemName));
                    OnPropertyChanged(nameof(CurrentBody_Station));
                    OnPropertyChanged(nameof(CurrentShipName));
                    navigationService.NavigateTo(settings.CurrentViewModel);
                }, DispatcherPriority.DataBind);
            }
        }

        private void OnCommandersUpdated(object? sender, EventArgs e)
        {
            OnStoreLive(null, true);
        }

        private void OnCurrentSystemChanged(object? sender, StarSystem? e)
        {
            OnPropertyChanged(nameof(CurrentSystemName));
            OnPropertyChanged(nameof(CurrentBody_Station));
            OnPropertyChanged(nameof(CurrentRegion));
        }

        private void OnCurrentBody_StationChanged(object? sender, string? e)
        {
            OnPropertyChanged(nameof(CurrentBody_Station));
        }

        private void OnCurrentShipChanged(object? sender, ShipInfo? e)
        {
            OnPropertyChanged(nameof(CurrentShipName));
        }

        internal async Task OnCloseAsync()
        {
            UiEnabled = false;

            statusNotice = "Closing...";
            OnPropertyChanged(nameof(CurrentSystemName));
            OnPropertyChanged(nameof(CurrentBody_Station));
            OnPropertyChanged(nameof(CurrentRegion));
            OnPropertyChanged(nameof(CurrentShipName));
            //Close pop-outs, notifications, and dispose the active view (must stay on UI thread)
            popOutService.CloseViews(settings.SelectedCommanderID);
            notificationService.Dispose();
            navigationService.CurrentView?.Dispose();

            //Switch to ClosingViewModel
            var closingVm = new ClosingViewModel();
            navigationService.SwitchToClosingView(closingVm);
            await Task.Delay(700);           

            var progress = new Progress<ShutdownProgress>(p =>
            {
                closingVm.Percentage = p.Percentage;
                closingVm.StatusMessage = p.Message;
                closingVm.IsIndeterminate = p.IsIndeterminate;
            });

            IProgress<ShutdownProgress> reporter = progress;
            await Task.Delay(500);
            //Stop journal watcher/ manager
            reporter.Report(new ShutdownProgress(15, "Stopping journal manager..."));
            await Task.Run(journalManager.Shutdown);
            await Task.Delay(500);

            //Save stores & settings
            reporter.Report(new ShutdownProgress(30, "Saving commander data & settings..."));
            await Task.Run(() =>
            {
                sharedData.SaveData();
                settings.SaveSettings();
            });
            await Task.Delay(500);

            //Optimize SQLite database (35% -> 90%)
            try
            {
                await Task.Run(() => databaseProvider.OnAppShutdownOptimiseAsync(progress, closingVm.Token));
            }
            catch (OperationCanceledException)
            {
                // User clicked "Skip Optimization"
            }
            catch (Exception)
            {
                // Log if desired, never block shutdown
            }

            // Release SQLite file handles (-wal / -shm)
            reporter.Report(new ShutdownProgress(95, "Closing database..."));
            await Task.Run(Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools);
            await Task.Delay(500);
            reporter.Report(new ShutdownProgress(100, "o7"));
            await Task.Delay(1000);
        }


        public override void Dispose()
        {
            
        }
    }
}
