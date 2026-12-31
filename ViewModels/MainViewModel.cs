using EliteJournalReader;
using ODEliteTracker.Database;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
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
using ODMVVM.Services.MessageBox;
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
            return Loc.Get("Main View");
        }

        public MainViewModel(NavigationService oDNavigationService,
                                      IManageJournalEvents journalManager,
                                      SharedDataStore sharedDataStore,
                                      NotificationService notificationService,
                                      IODDatabaseProvider databaseProvider,
                                      SettingsStore settings,
                                      TickDataStore tickDataStore,
                                      PopOutService popOutService,
                                      AdditionalWindowService additionalWindowService,
                                      OdExplorerImportService odExplorer,
                                      JournalRescanService rescanService,
                                      Func<BuildLinkService> getBuildLinks)
        {
            navigationService = oDNavigationService;
            navigationService.ButtonAdded += NavigationService_ButtonAdded;
            navigationService.ButtonRemoved += NavigationService_ButtonRemoved;
            navigationService.CurrentViewLive += NavigationService_CurrentViewLive;

            this.journalManager = journalManager;
            this.sharedData = sharedDataStore;
            this.notificationService = notificationService;
            this.databaseProvider = databaseProvider;
            this.settings = settings;
            this.tickDataStore = tickDataStore;
            this.popOutService = popOutService;
            this.additionalWindowService = additionalWindowService;
            this.odExplorer = odExplorer;
            this.rescanService = rescanService;
            this.getBuildLinks = getBuildLinks;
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
            OpenShipEditorCommand = new ODRelayCommand(OnOpenShipEditor);
            CopyToClipboardCommand = new ODRelayCommand<string?>(CopyToClipboard);
        }

        public override bool IsLive => true;
        private readonly NavigationService navigationService;
        private readonly OdExplorerImportService odExplorer;
        private readonly JournalRescanService rescanService;
        private readonly Func<BuildLinkService> getBuildLinks;
        private readonly IManageJournalEvents journalManager;
        private readonly SharedDataStore sharedData;
        private readonly NotificationService notificationService;
        private readonly IODDatabaseProvider databaseProvider;
        private readonly SettingsStore settings;
        private readonly TickDataStore tickDataStore;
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

        public bool IsJournalLive => journalManager.IsLive;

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
        private string statusNotice = Loc.Get("Reading Logs...");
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
        public ICommand OpenShipEditorCommand { get; }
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

        private void OnOpenShipEditor(object? obj)
        {
            if (sharedData.CurrentShipInfo is { } ship)
                getBuildLinks().OpenShip(ship);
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
                ShowCommanders(manager);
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
            popOutService.CloseViews(selectedCommander?.Id ?? 0);
            additionalWindowService.CloseWindows();
            _ = ChangeCommander();
        }

        /// <summary>
        /// Opens everything that is on screen again, for when the language changes, as views keep text that they made while loading.
        /// The settings are left as they are.
        /// </summary>
        public void ReloadViews()
        {
            if (!UiEnabled)
                return;

            var active = Application.Current.Windows.OfType<Window>().FirstOrDefault(x => x.IsActive);
            var mainView = navigationService.CurrentView is null or SettingsViewModel or LoadingViewModel ? null : navigationService.CurrentView.GetType();

            // A view that is open in two places is shared, so all are let go before any is made again
            if (mainView != null)
                navigationService.SwitchToLoadingAndReleaseInstance();
            var windows = additionalWindowService.UnloadViews();

            // The loading screen has to be drawn first. A view that is ready at once would otherwise be given to the old controls
            Application.Current.Dispatcher.BeginInvoke(() =>
            {
                additionalWindowService.LoadViews(windows);
                // Not if the user has gone somewhere else
                if (mainView != null && navigationService.CurrentView is LoadingViewModel)
                    navigationService.NavigateTo(mainView);
            }, DispatcherPriority.Background);

            popOutService.CloseViews(settings.SelectedCommanderID);
            popOutService.OpenSavedViews(settings.SelectedCommanderID);
            active?.Activate();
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
            //navigationService.SwitchToLoadingAndReleaseInstance();
            navigationService.NavigateTo<LoadingViewModel>();
            //Not waited for, as it can take a long time to fail. The BGS view updates itself when a new tick arrives
            _ = Task.Run(tickDataStore.CheckForNewTick);
            if (navigationService.CurrentView is LoadingViewModel)
            {
                //Before the journals are read, as those it brings over can include commanders with none left to read
                await OfferOdExplorerImport(window);

                var started = await journalManager.Initialise().ConfigureAwait(true);

                if (started == false)
                {
                    navigationService.CanChangeViews = true;
                    navigationService.NavigateTo<SettingsViewModel>();
                    UiEnabled = true;
                    ShowNoLogsMessage(window, JournalManager.SelectedCommander?.JournalPath);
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
            //navigationService.NavigateTo<LoadingViewModel>();
            await Task.Run(journalManager.ChangeCommander).ConfigureAwait(true);
            OnPropertyChanged(nameof(CurrentSystemName));
            OnPropertyChanged(nameof(CurrentBody_Station));
        }

        /// <summary>Reads the journals in a folder. OnStoreLive goes back to the last open view once everything has loaded.</summary>
        public async Task ReadNewDirectory(string path)
        {
            popOutService.CloseViews(settings.SelectedCommanderID);
            additionalWindowService.CloseWindows();
            UiEnabled = false;
            OnPropertyChanged(nameof(CurrentSystemName));
            navigationService.NavigateTo<LoadingViewModel>();

            try
            {
                await Task.Run(() => journalManager.ReadNewDirectory(path)).ConfigureAwait(true);
            }
            finally
            {
                //There may still be no commander to load
                if (!journalManager.IsLive)
                {
                    navigationService.CanChangeViews = true;
                    navigationService.NavigateTo<SettingsViewModel>();
                    UiEnabled = true;
                    ShowNoLogsMessage(Application.Current.MainWindow, JournalManager.Commanders.Count == 0 ? path : JournalManager.SelectedCommander?.JournalPath);
                }
            }
        }

        #region OD Explorer
        /// <summary>Asked once, and only when OD Explorer has something that isn't in the journal folder.</summary>
        private async Task OfferOdExplorerImport(Window? window)
        {
            if (settings.OdExplorerImportOffered || !odExplorer.Exists)
                return;

            SetLoadingStatus(Loc.Get("Checking OD Explorer..."), 0);
            if (await odExplorer.Check() is not { HasAnythingNew: true } contents)
                return;

            var answer = AskToImport(window, contents, Loc.Get("You can also do this later in Settings, under Database."));
            if (answer is not (MessageBoxResult.Yes or MessageBoxResult.No))
                return;

            if (answer != MessageBoxResult.Yes)
            {
                settings.SetOdExplorerImportOffered(true);
                return;
            }

            // Asked again for the rest if the app is closed before it has finished
            await ImportFromOdExplorer(window, contents);
            settings.SetOdExplorerImportOffered(true);
            await SelectImportedCommander();
        }

        /// <summary>The button in Settings. Imports anything new, then offers to delete the old database.</summary>
        public async Task OpenOdExplorerImport(Window? window)
        {
            var contents = await odExplorer.Check();
            if (contents is null)
            {
                ODDialogService.ShowWithOwner(window, Loc.Get("OD Explorer"), Loc.Get("OD Explorer's database couldn't be read. The app log has more details."));
                return;
            }

            if (!contents.HasAnythingNew)
            {
                AskToDelete(window, Loc.Get("Everything in OD Explorer's database is already here or in your journal folder."), contents.Size);
                return;
            }

            if (AskToImport(window, contents, string.Empty) != MessageBoxResult.Yes)
                return;

            settings.SetOdExplorerImportOffered(true);
            await RunWhileStopped(() => ImportFromOdExplorer(window, contents));
        }

        /// <summary>Shows the loading view and stops reading journals while the database is worked on, then loads the commander again.</summary>
        private async Task RunWhileStopped(Func<Task> work)
        {
            popOutService.CloseViews(settings.SelectedCommanderID);
            additionalWindowService.CloseWindows();
            UiEnabled = false;
            navigationService.NavigateTo<LoadingViewModel>();
            try
            {
                await ((JournalManager)journalManager).RunWhileStopped(work).ConfigureAwait(true);
            }
            finally
            {
                if (!((JournalManager)journalManager).IsLive)
                {
                    navigationService.CanChangeViews = true;
                    navigationService.NavigateTo<SettingsViewModel>();
                    UiEnabled = true;
                }
            }
        }

        private static MessageBoxResult AskToImport(Window? window, OdExplorerContents contents, string note)
        {
            var lines = new List<string>();
            if (contents.Files.Count > 0)
                lines.Add(Loc.Format($"OD Explorer has {contents.Files.Count:N0} journals that aren't in your journal folder, from {contents.Oldest:d MMM yyyy} to {contents.Newest:d MMM yyyy}."));
            if (contents.IgnoredSystems > 0)
                lines.Add(Loc.Format($"Ignored systems to bring over: {contents.IgnoredSystems:N0}"));
            lines.Add(Loc.Get("Do you want to import them?"));
            if (note.Length > 0)
                lines.Add(note);

            return ODDialogService.ShowWithOwner(window, Loc.Get("Import from OD Explorer?"), string.Join("\n\n", lines), MessageBoxButton.YesNo);
        }

        private async Task ImportFromOdExplorer(Window? window, OdExplorerContents contents)
        {
            SetLoadingStatus(Loc.Get("Importing from OD Explorer..."), 0);
            var progress = new Progress<int>(x => SetLoadingStatus(Loc.Get("Importing from OD Explorer..."), x));

            if (!await odExplorer.Import(contents, progress))
            {
                ODDialogService.ShowWithOwner(window, Loc.Get("OD Explorer"), Loc.Get("Some of OD Explorer's data couldn't be imported. The app log has more details.\n\nIts database hasn't been changed."));
                return;
            }

            var done = Loc.Get("Everything from OD Explorer has been imported.");
            if (contents.Files.Count > 0 && contents.Oldest < settings.JournalAgeDateTime)
                done += "\n\n" + Loc.Format($"Log Age in Settings only goes back to {settings.JournalAgeDateTime:d MMM yyyy}. Choose Load All there to see everything.");
            AskToDelete(window, done, contents.Size);
        }

        private void AskToDelete(Window? window, string message, long size)
        {
            var text = SizeText(size);

            if (ODDialogService.ShowWithOwner(window, Loc.Get("Delete OD Explorer's database?"),
                message + "\n\n" + Loc.Format($"Its database is no longer needed. Do you want to delete it, to free up {text}?\n\nThis can't be undone. Journals that are no longer in your journal folder would then only be kept here, and Reset Database would delete them for good."),
                MessageBoxButton.YesNo, Loc.Get("Delete"), Loc.Get("Keep")) != MessageBoxResult.Yes)
                return;

            if (!odExplorer.Delete())
                ODDialogService.ShowWithOwner(window, Loc.Get("OD Explorer"), Loc.Get("The database couldn't be deleted. Close OD Explorer, then try again in Settings, under Database."));
        }

        /// <summary>With no journals in the usual folder there is nothing to say who to load, so use whoever played last.</summary>
        private async Task SelectImportedCommander()
        {
            if (settings.SelectedCommanderID > 0 || new JournalWatcher(JournalPath.GetJournalPath(), true).HasFiles())
                return;

            var provider = (ODEliteTrackerDatabaseProvider)databaseProvider;
            var newest = DateTime.MinValue;
            foreach (var commander in await provider.GetAllJournalCommanders())
            {
                if (await provider.GetNewestEntryTime(commander.Id) is not { } time || time <= newest)
                    continue;
                newest = time;
                settings.SelectedCommanderID = commander.Id;
            }
        }

        private void SetLoadingStatus(string text, int percentage)
        {
            if (navigationService.CurrentView is not LoadingViewModel loading)
                return;
            loading.StatusText = text;
            loading.Percentage = percentage;
        }
        #endregion

        /// <summary>For the button in Settings.</summary>
        public async Task RescanLogs(Window? window)
        {
            var title = Loc.Get("Rescan All Logs");
            if (ODDialogService.ShowWithOwner(window, title,
                Loc.Get("This reads every journal in your journal folder again, adds anything that was missed and removes anything saved twice. Journals that are no longer in the folder are left as they are.\n\nIt can take several minutes, and you can't use the app until it has finished."),
                MessageBoxButton.YesNo, Loc.Get("Rescan"), Loc.Get("Cancel")) != MessageBoxResult.Yes)
                return;

            RescanResult? result = null;
            await RunWhileStopped(async () =>
            {
                SetLoadingStatus(Loc.Get("Checking the journals..."), 0);
                result = await rescanService.Rescan(new Progress<int>(x => SetLoadingStatus(Loc.Get("Checking the journals..."), x)));
            });
            if (result is null)
                return;

            var message = result.Added == 0 && result.Removed == 0
                ? Loc.Format($"Journals checked: {result.Journals:N0}\n\nNothing was missing or saved twice.")
                : Loc.Format($"Journals checked: {result.Journals:N0}\nMissing entries added: {result.Added:N0}\nEntries saved twice and removed: {result.Removed:N0}");
            if (result.Failed > 0)
                message += "\n\n" + Loc.Format($"Journals that couldn't be read: {result.Failed:N0}. The app log has more details.");
            ODDialogService.ShowWithOwner(window, title, message);
        }

        #region Compact Database
        private static string SizeText(long bytes)
        {
            var megabytes = bytes / 1_000_000d;
            return megabytes >= 1000 ? $"{megabytes / 1000:N1} GB" : $"{megabytes:N0} MB";
        }

        /// <summary>For the button in Settings.</summary>
        public async Task CompactDatabase(Window? window)
        {
            var provider = (ODEliteTrackerDatabaseProvider)databaseProvider;
            var title = Loc.Get("Compact Database");
            var estimate = await provider.GetCompactEstimate();
            var size = SizeText(estimate.Size);
            var saving = SizeText(estimate.Saving);
            var needed = SizeText(estimate.Needed);

            if (!estimate.IsWorthDoing)
            {
                ODDialogService.ShowWithOwner(window, title, Loc.Format($"The database is {size}. There is nothing worth saving at the moment."));
                return;
            }

            if (!estimate.HasRoom)
            {
                ODDialogService.ShowWithOwner(window, title, Loc.Format($"The database is {size}, and compacting it could save about {saving}.\n\nIt needs {needed} of free disk space while it works, and there isn't enough."));
                return;
            }

            if (ODDialogService.ShowWithOwner(window, title,
                Loc.Format($"The database is {size}, and compacting it could save about {saving}.\n\nIt can take a few minutes, and needs {needed} of free disk space while it works. You can't use the app until it has finished."),
                MessageBoxButton.YesNo, Loc.Get("Compact"), Loc.Get("Cancel")) != MessageBoxResult.Yes)
                return;

            long? result = null;
            await RunWhileStopped(async () =>
            {
                SetLoadingStatus(Loc.Get("Compacting the database..."), 0);
                result = await provider.CompactAsync();
            });

            ODDialogService.ShowWithOwner(window, title, result is { } now
                ? Loc.Format($"The database is now {SizeText(now)}. It was {size}.")
                : Loc.Get("The database couldn't be compacted, and has been left as it was. The app log has more details."));
        }
        #endregion

        /// <summary>Everything a returning player has can be older than Log Age, which looks as if nothing was found.</summary>
        private async Task CheckLogAge(int commanderId)
        {
            if (settings.LogAgeKeptFor.Contains(commanderId)
                || await ((ODEliteTrackerDatabaseProvider)databaseProvider).GetNewestEntryTime(commanderId) is not { } newest
                || newest >= settings.JournalAgeDateTime
                || commanderId != settings.SelectedCommanderID)
                return;

            var answer = ODDialogService.ShowWithOwner(Application.Current.MainWindow, Loc.Get("Nothing Recent to Show"),
                Loc.Format($"The newest journal for this commander is from {newest:d MMM yyyy}, but Log Age in Settings only goes back to {settings.JournalAgeDateTime:d MMM yyyy}.\n\nDo you want to load everything?"),
                MessageBoxButton.YesNo, Loc.Get("Load All"));

            if (answer == MessageBoxResult.No)
                settings.SetLogAgeKeptFor(settings.LogAgeKeptFor.Append(commanderId));
            if (answer != MessageBoxResult.Yes)
                return;

            settings.JournalAge = JournalLogAge.All;
            await ChangeCommander();
        }

        /// <summary>Says why Settings has opened, and what to do there.</summary>
        private void ShowNoLogsMessage(Window? window, string? path)
        {
            if (string.IsNullOrEmpty(path))
                path = JournalPath.GetJournalPath();

            if (JournalManager.Commanders.Count == 0)
            {
                ODDialogService.ShowWithOwnerNonBlocking(window, Loc.Get("No Commanders Found"),
                    Loc.Format($"No commanders were found in this folder:\n{path}\n\nIf your journal files are somewhere else, select Scan Directory in Settings and choose the folder they are in."));
                return;
            }

            ODDialogService.ShowWithOwnerNonBlocking(window, Loc.Get("No Journal Logs Found"),
                Loc.Format($"No journal files were found in this folder:\n{path}\n\nChoose another commander, or select Scan Directory in Settings and choose the folder your journal files are in."));
        }

        private void OnStoreLive(object? sender, bool e)
        {
            if (e && journalManager.IsResettingDatabase)
                return;

            if (e && journalManager is JournalManager manager)
            {
                Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    if (journalManager.IsResettingDatabase)
                        return;

                    ShowCommanders(manager);
                    OnPropertyChanged(nameof(CurrentSystemName));
                    OnPropertyChanged(nameof(CurrentBody_Station));
                    OnPropertyChanged(nameof(CurrentRegion));
                    OnPropertyChanged(nameof(CurrentShipName));

                    OpenSavedWindows(settings.SelectedCommanderID);

                    if (navigationService.CurrentView is LoadingViewModel)
                    {
                        navigationService.NavigateTo(settings.CurrentViewModel);
                    }

                    _ = CheckLogAge(settings.SelectedCommanderID);
                }, DispatcherPriority.DataBind);
            }
        }


        private int windowsOpenedFor;

        private void OpenSavedWindows(int commanderId)
        {
            //Loading the same commander again, such as with the refresh button, puts back what was open
            if (settings.StartWithWindowsClosed.Contains(commanderId) && windowsOpenedFor != commanderId)
                settings.ForgetOpenWindows(commanderId);

            windowsOpenedFor = commanderId;
            popOutService.OpenSavedViews(commanderId);
            additionalWindowService.OpenSavedWindows(commanderId);
        }

        private void OnCommandersUpdated(object? sender, EventArgs e)
        {
            if (journalManager is not JournalManager manager)
                return;

            //Only the list. This also happens when saving the settings, with the overlays open, and before the journals have loaded
            Application.Current.Dispatcher.InvokeAsync(() =>
            {
                if (!journalManager.IsResettingDatabase)
                    ShowCommanders(manager);
            }, DispatcherPriority.DataBind);
        }

        private void ShowCommanders(JournalManager manager)
        {
            var cmdrs = manager.Commanders.Select(x => new JournalCommanderVM(x));

            JournalCommanders.ClearCollection();
            JournalCommanders.AddRange(cmdrs.Where(x => x.MigratedTo < 0));
            SelectedCommander = JournalCommanders.FirstOrDefault(x => x.Id == settings.SelectedCommanderID);
            OnPropertyChanged(nameof(JournalCommanders));
            OnPropertyChanged(nameof(SelectedCommander));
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

            statusNotice = Loc.Get("Closing...");
            OnPropertyChanged(nameof(CurrentSystemName));
            OnPropertyChanged(nameof(CurrentBody_Station));
            OnPropertyChanged(nameof(CurrentRegion));
            OnPropertyChanged(nameof(CurrentShipName));
            //Close pop-outs, notifications, and dispose the active view (must stay on UI thread)
            popOutService.CloseViews(settings.SelectedCommanderID);
            additionalWindowService.CloseWindows();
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
            reporter.Report(new ShutdownProgress(15, Loc.Get("Stopping journal manager...")));
            await Task.Run(journalManager.Shutdown);
            await Task.Delay(500);

            //Save stores & settings
            reporter.Report(new ShutdownProgress(30, Loc.Get("Saving commander data & settings...")));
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
            reporter.Report(new ShutdownProgress(95, Loc.Get("Closing database...")));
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