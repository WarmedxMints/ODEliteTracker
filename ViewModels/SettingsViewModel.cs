using ODCapi.Services;
using ODEliteTracker.EDSM;
using ODEliteTracker.EventServer;
using ODEliteTracker.Inara;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Models.Engineering;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.Themes;
using ODEliteTracker.ViewModels.Dialogs;
using ODEliteTracker.ViewModels.ModelViews;
using ODEliteTracker.Views.Dialogs;
using ODEliteTracker.WebServer;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Commands;
using ODMVVM.Extensions;
using ODMVVM.Helpers;
using ODMVVM.Services.MessageBox;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace ODEliteTracker.ViewModels
{
    public sealed class SettingsViewModel : ODViewModel
    {
        public override string ToString()
        {
            return Loc.Get("Settings View");
        }

        public SettingsViewModel(ThemeManager themeManager,
                                 SettingsStore settings,
                                 NavigationService navigationService,
                                 IODDatabaseProvider databaseProvider,
                                 IManageJournalEvents journalManager,
                                 CAPIService capiService,
                                 MainViewModel mainViewModel,
                                 EdsmApiService edsmApiService,
                                 EdsmLogProcessor edsmLogProcessor,
                                 InaraLogProcessor inaraLogProcessor,
                                 InaraApiService inaraApiService,
                                 EventServerService eventServerService,
                                 EventServerLogProcessor eventServerLogProcessor,
                                 WebServerService webServer,
                                 NotificationService notificationService,
                                 OdExplorerImportService odExplorer)
        {
            this.notificationService = notificationService;
            this.odExplorer = odExplorer;
            this.themeManager = themeManager;
            this.settings = settings;
            this.navigationService = navigationService;
            this.databaseProvider = databaseProvider;
            this.journalManager = journalManager;
            this.capiService = capiService;
            this.mainViewModel = mainViewModel;
            this.edsmApiService = edsmApiService;
            this.edsmLogProcessor = edsmLogProcessor;
            this.inaraLogProcessor = inaraLogProcessor;
            this.inaraApiService = inaraApiService;
            this.webServer = webServer;
            EventServer = new(eventServerService, eventServerLogProcessor, settings);
            OpenUrlCommand = new ODRelayCommand<string>(OpenUrl);
            MoveAutoCopyUpCommand = new ODRelayCommand<AutoCopySource>(x => MoveAutoCopy(x, -1), x => AutoCopyOrder.IndexOf(x) > 0);
            MoveAutoCopyDownCommand = new ODRelayCommand<AutoCopySource>(x => MoveAutoCopy(x, 1), x => AutoCopyOrder.IndexOf(x) < AutoCopyOrder.Count - 1);

            MigrateComannder = new ODRelayCommand(OnMigrate);
            ChangeJourneyDirectoryCommand = new ODRelayCommand(OnChangeJournalDirectory, (_) => SelectedCommander != null && SelectedCommander?.Id != settings.SelectedCommanderID);
            SaveCommanderChanges = new ODAsyncRelayCommand(OnSaveCommanderChanges, () => JournalCommanderViews.Any(x => x.HasUnsavedChanges));
            ReadNewDirectoryCommand = new ODAsyncRelayCommand(OnReadNewDirectory);
            OdExplorerCommand = new ODAsyncRelayCommand<Window?>(OnOdExplorer);
            RescanLogsCommand = new ODAsyncRelayCommand<Window?>(mainViewModel.RescanLogs);
            CompactDatabaseCommand = new ODAsyncRelayCommand<Window?>(mainViewModel.CompactDatabase);
            DeleteCommander = new ODAsyncRelayCommand<Window?>(OnDeleteCommander, (_) => SelectedCommander?.Id != settings.SelectedCommanderID);
            ResetDataBaseCommand = new ODAsyncRelayCommand<Window?>(OnResetDataBase);
            CAPIButtonCommand = new ODAsyncRelayCommand(OnCAPIButtonPressed, () => CAPISate is not (State.AwaitingCallback or State.Cooldown));
            VerifyEdsmCommand = new ODAsyncRelayCommand(OnVerifyEdsm, () => SelectedCommander is { IsLegacy: false, IsVerifyingEdsm: false });
            SendEdsmCommand = new ODAsyncRelayCommand(OnSendEdsm, () => SelectedCommander is { CanUseEdsm: true } cmdr && cmdr.Id == settings.SelectedCommanderID);
            SendInaraCommand = new ODAsyncRelayCommand(OnSendInara, () => SelectedCommander is { CanUseInara: true } cmdr && cmdr.Id == settings.SelectedCommanderID);
            VerifyInaraCommand = new ODAsyncRelayCommand(VerifyInaraAsync, () => SelectedCommander is { IsVerifyingInara: false });

            EditThemesCommand = new ODRelayCommand((_) => navigationService.NavigateTo<ThemesViewModel>());
            themeManager.ThemesChanged += OnThemesChanged;

            FontChoices = [.. FontChoice.AllBuiltIn.Append(settings.GetCurrentFont()).Distinct()];
            TextSizes =
            [
                new(Loc.GetLive("Small"), () => CurrentSizes.Small, x => SetFontSizes(CurrentSizes with { Small = x })),
                new(Loc.GetLive("Normal"), () => CurrentSizes.Regular, x => SetFontSizes(CurrentSizes with { Regular = x })),
                new(Loc.GetLive("Large"), () => CurrentSizes.Large, x => SetFontSizes(CurrentSizes with { Large = x })),
                new(Loc.GetLive("Extra Large"), () => CurrentSizes.ExtraLarge, x => SetFontSizes(CurrentSizes with { ExtraLarge = x })),
            ];
            ResetFontSizesCommand = new ODRelayCommand(_ => SetFontSizes(null), _ => CurrentSizes != FontSizes.GetDefault(themeManager.FontInUse));
            _ = FindInstalledFonts();

            CopyWebAddressCommand = new ODRelayCommand(OnCopyWebAddress, (_) => webServer.IsRunning);
            OpenWebAddressCommand = new ODRelayCommand(OnOpenWebAddress, (_) => webServer.IsRunning);
            ApplyWebServerPortCommand = new ODAsyncRelayCommand(OnApplyWebServerPort, () => WebServerPortChanged);
            webServerPort = settings.WebServerSettings.Port.ToString();

            webServer.StateChanged.Subscribe(OnWebServerStateChanged);
            this.capiService.StateChange += OnCAPIStateChange;
            _ = LoadCommanders();

            ((JournalManager)journalManager).OnCommanderChanged.Subscribe(OnCommanderChanged);
            OnModelLive(true);
        }

        // Named handlers so Dispose removes the same delegates it added. A new lambda would not match and the
        // disposed view model would stay subscribed.
        private void OnWebServerStateChanged(object? sender, EventArgs e)
        {
            OnPropertyChanged(nameof(WebServerEnabled));
            OnPropertyChanged(nameof(WebServerAllowLan));
            OnPropertyChanged(nameof(WebServerStatus));
            // The server may have moved to another port if the saved one was unavailable.
            WebServerPort = settings.WebServerSettings.Port.ToString();
        }

        private void OnCommanderChanged(object? sender, JournalCommander e) => _ = LoadCommanders();

        public override void Dispose()
        {
            this.capiService.StateChange -= OnCAPIStateChange;
            ((JournalManager)journalManager).OnCommanderChanged.Unsubscribe(OnCommanderChanged);
            webServer.StateChanged.Unsubscribe(OnWebServerStateChanged);
            EventServer.Dispose();
        }

        public EventServerVM EventServer { get; }

        #region Auto copy
        public ICommand MoveAutoCopyUpCommand { get; }
        public ICommand MoveAutoCopyDownCommand { get; }
        public List<AutoCopySource> AutoCopyOrder => settings.AutoCopySettings.GetOrder();

        private void MoveAutoCopy(AutoCopySource source, int places)
        {
            settings.AutoCopySettings.Move(source, places);
            OnPropertyChanged(nameof(AutoCopyOrder));
        }
        #endregion

        private readonly ThemeManager themeManager;
        private readonly NotificationService notificationService;
        private readonly OdExplorerImportService odExplorer;
        private readonly SettingsStore settings;
        private readonly NavigationService navigationService;
        private readonly IODDatabaseProvider databaseProvider;
        private readonly IManageJournalEvents journalManager;
        private readonly CAPIService capiService;
        private readonly MainViewModel mainViewModel;
        private readonly EdsmApiService edsmApiService;
        private readonly EdsmLogProcessor edsmLogProcessor;
        private readonly InaraLogProcessor inaraLogProcessor;
        private readonly InaraApiService inaraApiService;
        private readonly WebServerService webServer;

        public override bool IsLive => true;

        private State CAPISate => capiService.CurrentState;
        public string CAPIStatus => capiService.CurrentState switch
        {
            State.AwaitingCallback => Loc.Get("Awaiting Callback"),
            State.Authorised => Loc.Format($"CMDR {capiService.CommanderName}\nLogged In"),
            State.NotAuthorised => Loc.Get("Authorisation Failed"),
            State.Cooldown => Loc.Get("Service Unreachable"),
            _ => Loc.Get("Logged Out"),
        };

        public string CAPIButtonText => capiService.CurrentState switch
        {
            State.Authorised => Loc.Get("Log Out"),
            State.Cooldown => Loc.Get("Cooldown"),
            _ => Loc.Get("Log In"),
        };

        public IReadOnlyList<ThemeChoice> Themes => settings.GetThemes();

        private bool isRenamingThemes;

        public ThemeChoice? CurrentTheme
        {
            get => isRenamingThemes ? null : settings.GetCurrentTheme();
            set
            {
                // The list has nothing picked for a moment while it is changing
                if (value != null && value != settings.GetCurrentTheme())
                    settings.UseTheme(value);
            }
        }

        public ICommand EditThemesCommand { get; }

        private void OnThemesChanged(object? sender, EventArgs e)
        {
            OnPropertyChanged(nameof(Themes));
            OnPropertyChanged(nameof(CurrentTheme));
        }

        /// <summary>The app's own, then those installed on the PC once they have been found.</summary>
        public IReadOnlyList<FontChoice> FontChoices { get; private set; }

        public FontChoice? CurrentFont
        {
            get => settings.GetCurrentFont();
            set
            {
                // The list has nothing picked for a moment while it is changing
                if (value is null || value == settings.GetCurrentFont())
                    return;

                settings.UseFont(value);
                OnFontChanged();
                OnPropertyChanged(nameof(CurrentFont));
            }
        }

        private async Task FindInstalledFonts()
        {
            var installed = await Task.Run(FontChoice.FindInstalled);
            FontChoices = [.. FontChoices.Union(installed)];
            OnPropertyChanged(nameof(FontChoices));
            OnPropertyChanged(nameof(CurrentFont));
        }

        public IReadOnlyList<FontSizeVM> TextSizes { get; }
        public ICommand ResetFontSizesCommand { get; }

        private FontSizes CurrentSizes => settings.FontSettings.GetSizes(themeManager.FontInUse);

        private void SetFontSizes(FontSizes? sizes)
        {
            settings.UseFontSizes(sizes);
            OnFontChanged();
        }

        public IReadOnlyList<Language> Languages => Loc.Languages;

        public Language CurrentLanguage
        {
            get => Loc.Current;
            set
            {
                if (value is null || value == Loc.Current)
                    return;

                settings.CurrentLanguage = value.Code;
                Loc.SetLanguage(value.Code);
                // It can need letters that the font doesn't have
                settings.ApplyFont();
                OnFontChanged();
                OnPropertyChanged(nameof(CurrentLanguage));
                // The chosen theme is the same one with another name, which isn't shown unless it is picked again
                isRenamingThemes = true;
                OnPropertyChanged(nameof(CurrentTheme));
                isRenamingThemes = false;
                OnThemesChanged(this, EventArgs.Empty);
                ScreenText.Refresh();
                // Once the list of languages has closed
                Application.Current.Dispatcher.BeginInvoke(mainViewModel.ReloadViews, DispatcherPriority.Background);
            }
        }

        /// <summary>Says when the chosen font can't be used, or nothing.</summary>
        public string FontNote => themeManager.FontInUse == CurrentFont ? string.Empty
            : Loc.Format($"{CurrentFont} doesn't have every letter of {CurrentLanguage}, so {themeManager.FontInUse} is used");

        private void OnFontChanged()
        {
            foreach (var size in TextSizes)
                size.Update();
            // Their buttons, which otherwise wait for the next click
            CommandManager.InvalidateRequerySuggested();
            notificationService.UpdateFontSize();
            OnPropertyChanged(nameof(FontNote));
        }

        public JournalLogAge LogAge
        {
            get
            {
                return settings.JournalAge;
            }
            set
            {
                settings.JournalAge = value;
                _ = ChangeJournalAge();
            }
        }

        public SystemWebSite SystemPreference
        {
            get => settings.StatusBarSettings.SystemSitePreference;
            set
            {
                settings.StatusBarSettings.SystemSitePreference = value;
                OnPropertyChanged(nameof(SystemPreference));
            }
        }
        public SystemWebSite StationBodyPreference
        {
            get => settings.StatusBarSettings.StationBodyPreference;
            set
            {
                settings.StatusBarSettings.StationBodyPreference = value;
                OnPropertyChanged(nameof(StationBodyPreference));
            }
        }
        public ShipyardWebSite ShipyardPrefence
        {
            get => settings.StatusBarSettings.ShipyardPreference;
            set
            {
                settings.StatusBarSettings.ShipyardPreference = value;
                OnPropertyChanged(nameof(ShipyardPrefence));
            }
        }

        public bool MinimiseToTray
        {
            get => settings.MinimizeToTray;
            set
            {
                settings.MinimizeToTray = value;
                OnPropertyChanged(nameof(MinimiseToTray));
            }
        }

        public bool OpenBuildLinks
        {
            get => settings.EngineeringViewSettings.OpenBuildLinks == true;
            set
            {
                if (!LinkRegistration.Set(settings, value))
                    ODDialogService.ShowWithOwner(Application.Current.MainWindow, Loc.Get("Links"), Loc.Get("Windows didn't allow that, so nothing has changed."));

                OnPropertyChanged(nameof(OpenBuildLinks));
            }
        }

        private ObservableCollection<JournalCommanderVM> journalCommanderViewModelCollection = [];
        public ObservableCollection<JournalCommanderVM> JournalCommanderViews
        {
            get => journalCommanderViewModelCollection;
            set => journalCommanderViewModelCollection = value;
        }

        private JournalCommanderVM? selectedCommander;
        public JournalCommanderVM? SelectedCommander
        {
            get => selectedCommander;
            set
            {
                selectedCommander = value;
                ((ODAsyncRelayCommand)VerifyEdsmCommand).RaiseCanExecuteChanged();
                ((ODAsyncRelayCommand)SendEdsmCommand).RaiseCanExecuteChanged();
                ((ODAsyncRelayCommand)SendInaraCommand).RaiseCanExecuteChanged();
                OnPropertyChanged(nameof(SelectedCommander));
                EventServer.Commander = value;
            }
        }

        public bool WebServerEnabled
        {
            get => settings.WebServerSettings.Enabled;
            set => _ = webServer.SetEnabledAsync(value);
        }

        public bool WebServerAllowLan
        {
            get => settings.WebServerSettings.AllowLan;
            set => _ = webServer.SetAllowLanAsync(value);
        }

        public string WebServerStatus => webServer.Status;

        private string webServerPort;
        public string WebServerPort
        {
            get => webServerPort;
            set
            {
                webServerPort = value;
                OnPropertyChanged(nameof(WebServerPort));
                ((ODAsyncRelayCommand)ApplyWebServerPortCommand).RaiseCanExecuteChanged();
            }
        }

        private bool WebServerPortChanged => int.TryParse(webServerPort, out var port)
                                             && WebServerService.IsValidPort(port)
                                             && port != settings.WebServerSettings.Port;

        private async Task OnApplyWebServerPort()
        {
            if (int.TryParse(webServerPort, out var port))
                await webServer.SetPortAsync(port);
        }

        #region Commands
        public ICommand OpenUrlCommand { get; }
        public ICommand MigrateComannder { get; }
        public ICommand ChangeJourneyDirectoryCommand { get; }
        public ICommand SaveCommanderChanges { get; }
        public ICommand DeleteCommander { get; }
        public ICommand ReadNewDirectoryCommand { get; }
        public ICommand OdExplorerCommand { get; }
        public ICommand RescanLogsCommand { get; }
        public ICommand CompactDatabaseCommand { get; }
        public bool HasOdExplorer => odExplorer.Exists;
        public ICommand ResetDataBaseCommand { get; }
        public ICommand CAPIButtonCommand { get; }
        public ICommand VerifyEdsmCommand { get; }
        /// <summary>Only for the commander in use, as that is whose account is being sent to.</summary>
        public ICommand SendEdsmCommand { get; }
        public ICommand SendInaraCommand { get; }
        public ICommand VerifyInaraCommand { get; }
        public ICommand CopyWebAddressCommand { get; }
        public ICommand OpenWebAddressCommand { get; }
        public ICommand ApplyWebServerPortCommand { get; }
        #endregion

        #region Command Methods
        private async Task VerifyInaraAsync()
        {
            if (SelectedCommander is null)
                return;

            var cmdr = SelectedCommander;
            cmdr.IsVerifyingInara = true;
            cmdr.InaraVerificationMessage = Loc.Get("Verifying Inara credentials...");

            try
            {
                var effectiveName = string.IsNullOrWhiteSpace(cmdr.InaraCommanderName)
                    ? (cmdr.IsLegacy ? cmdr.Name.Replace(" (Legacy)", string.Empty) : cmdr.Name)
                    : cmdr.InaraCommanderName.Trim();

                var (isValid, message) = await inaraApiService.VerifyCredentialsAsync(effectiveName, cmdr.InaraApiKey);
                cmdr.InaraVerificationMessage = message;
            }
            finally
            {
                cmdr.IsVerifyingInara = false;
            }
        }

        private async Task OnCAPIButtonPressed()
        {
            var activeCommander = JournalCommanderViews.FirstOrDefault(x => x.Id == settings.SelectedCommanderID);

            if (activeCommander == null)
            {
                return;
            }

            switch (capiService.CurrentState)
            {
                case State.NotAuthorised:
                case State.LoggedOut:
                    await capiService.Login(activeCommander.Name, activeCommander.Name.Contains("(Legacy)"));
                    break;
                case State.AwaitingCallback:
                    return;
                case State.Authorised:
                    capiService.LogOut();
                    break;
                default:
                    break;
            }

            OnPropertyChanged(nameof(CAPIStatus));
            OnPropertyChanged(nameof(CAPIButtonText));
            OnPropertyChanged(nameof(CAPISate));
            OnPropertyChanged(nameof(CAPIButtonCommand));
        }

        private void OpenUrl(string? url)
        {
            if (string.IsNullOrEmpty(url))
                return;
            ODMVVM.Helpers.OperatingSystem.OpenUrl(url);
        }

        private void OnChangeJournalDirectory(object? obj)
        {
            if (SelectedCommander == null)
            {
                return;
            }

            var directory = ODDialogService.DirectorySelectDialog(SelectedCommander.JournalPath);

            if (string.IsNullOrEmpty(directory) == false && SelectedCommander != null)
            {
                SelectedCommander.JournalPath = directory;
                _ = OnSaveCommanderChanges();
            }
        }

        private void OnMigrate(object? obj)
        {
            var currentCommander = databaseProvider.GetCommander(settings.SelectedCommanderID);

            if (currentCommander == null)
            {
                return;
            }

            var currentCMDRVM = new JournalCommanderVM(currentCommander);

            var vm = new MigrationDialogViewModel(databaseProvider, currentCMDRVM);

            var dialog = new MigrationDialogView()
            {
                Owner = Application.Current.MainWindow,
                DataContext = vm,
            };

            var result = dialog.ShowDialog();

            if (result == true)
            {
                _ = mainViewModel.UpdateCommanders();
                return;
            }
        }

        private async Task OnDeleteCommander(Window? window)
        {
            if (SelectedCommander is null)
                return;

            var result = ODDialogService.ShowWithOwner(window, Loc.Get("Delete CMDR?"), Loc.Format($"Delete CMDR {SelectedCommander.Name}?"), MessageBoxButton.OKCancel);

            if (result == MessageBoxResult.OK)
            {
                var commanderId = SelectedCommander.Id;
                navigationService.NavigateTo<LoadingViewModel>();
                try
                {
                    await Task.Run(() => databaseProvider.DeleteCommander(commanderId)).ConfigureAwait(true);
                    await journalManager.UpdateCommanders();
                    await LoadCommanders();
                }
                finally
                {
                    navigationService.NavigateTo<SettingsViewModel>();
                }
            }
        }

        private async Task OnOdExplorer(Window? window)
        {
            await mainViewModel.OpenOdExplorerImport(window);
            OnPropertyChanged(nameof(HasOdExplorer));
        }

        private async Task OnReadNewDirectory()
        {
            var directory = ODDialogService.DirectorySelectDialog();

            if (string.IsNullOrEmpty(directory) == false)
            {
                await mainViewModel.ReadNewDirectory(directory);
            }
        }

        private async Task OnSaveCommanderChanges()
        {
            if (JournalCommanderViews == null || JournalCommanderViews.Count == 0)
                return;

            foreach (var commander in JournalCommanderViews)
            {
                if (commander.ReopenWindows)
                    settings.StartWithWindowsClosed.Remove(commander.Id);
                else
                    settings.StartWithWindowsClosed.Add(commander.Id);
            }

            //This also saves the settings
            EventServer.SaveCommanders();

            var savedCommanders = await databaseProvider.GetAllJournalCommanders();
            foreach (var commander in JournalCommanderViews)
            {
                // Prevent enabling EDSM without an API key
                if (commander.UseEDSM && string.IsNullOrWhiteSpace(commander.EdsmApiKey))
                {
                    commander.UseEDSM = false;
                    commander.EdsmVerificationMessage = Loc.Get("Enter and verify an EDSM API Key first.");
                }

                var previousDetails = savedCommanders.FirstOrDefault(cmdr => cmdr.Id == commander.Id);
                var cmddRecord = commander.ToRecord();
                var credentialsChanged = false;
                if (previousDetails != null)
                {
                    credentialsChanged = !string.Equals(previousDetails.InaraApiKey?.Trim(), commander.InaraApiKey?.Trim(), StringComparison.Ordinal)
                                         || !string.Equals(previousDetails.InaraCommanderName?.Trim(), commander.InaraCommanderName?.Trim(), StringComparison.OrdinalIgnoreCase);

                    if (credentialsChanged)
                    {
                        databaseProvider.UpdateCommanderInaraSync(commander.Id, DateTime.MinValue);
                        cmddRecord.LastInaraSyncUtc = DateTime.MinValue;
                    }
                }
                var savedCommander = databaseProvider.AddCommander(
                    cmddRecord,
                    updateHidden: true,
                    updateCAPI: true,
                    updateEDDN: true,
                    updateEDSM: true,
                    updateInara: true);

                // Apply changes to the active commander immediately
                if (savedCommander.Id == settings.SelectedCommanderID)
                {
                    edsmLogProcessor.ApplySettings(savedCommander);

                    bool wasInaraEnabled = ((JournalManager)journalManager).SelectedCommander?.CanUseInara ?? false;

                    if (savedCommander.CanUseInara)
                    {
                        inaraApiService.CommanderName = savedCommander.EffectiveInaraCommanderName.Trim();
                        inaraApiService.ApiKey = savedCommander.InaraApiKey.Trim();

                        // Kick off missed-history catch-up immediately if Inara was just enabled
                        if (!wasInaraEnabled || credentialsChanged)
                        {
                            inaraLogProcessor?.TriggerHistorySync(savedCommander, true);
                        }
                        continue;
                    }
                    inaraApiService.CommanderName = string.Empty;
                    inaraApiService.ApiKey = string.Empty;
                    inaraApiService.ResetState();
                }
            }

            foreach (var commander in JournalCommanderViews)
                commander.MarkSaved();

            await journalManager.UpdateCommanders();
        }

        private void OnCommanderPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
            => ((ODAsyncRelayCommand)SaveCommanderChanges).RaiseCanExecuteChanged();

        private async Task OnResetDataBase(Window? window)
        {
            var dialog = ODDialogService.ShowWithOwner(window, Loc.Get("Reset Database?"), Loc.Get("This will delete all commanders and their records.\nAre you sure?"), MessageBoxButton.YesNo);

            if (dialog == MessageBoxResult.No)
                return;

            JournalCommanderViews.ClearCollection();
            SelectedCommander = null;
            OnPropertyChanged(nameof(JournalCommanderViews));
            OnPropertyChanged(nameof(SelectedCommander));
            settings.SelectedCommanderID = 0;
            //What was imported goes too, and the commanders are given new IDs
            settings.SetOdExplorerImportOffered(false);
            settings.SetLogAgeKeptFor([]);
            settings.StartWithWindowsClosed.Clear();
            navigationService.ShowLoadingScreen();
            if (navigationService.CurrentView is LoadingViewModel viewModel)
            {
                viewModel.StatusText = Loc.Get("Resetting Database...");
                await journalManager.ResetDatabase();
            }
        }
        private async Task OnVerifyEdsm()
        {
            if (SelectedCommander is null || SelectedCommander.IsLegacy)
                return;

            var selectedId = SelectedCommander.Id;
            SelectedCommander.IsVerifyingEdsm = true;
            SelectedCommander.EdsmVerificationMessage = Loc.Get("Verifying credentials with EDSM...");

            try
            {
                var nameToTest = string.IsNullOrWhiteSpace(SelectedCommander.EdsmCommanderName)
                    ? SelectedCommander.Name
                    : SelectedCommander.EdsmCommanderName.Trim();

                var keyToTest = SelectedCommander.EdsmApiKey.Trim();

                var (isValid, message) = await edsmApiService.VerifyCredentialsAsync(nameToTest, keyToTest);

                if (!isValid)
                {
                    SelectedCommander.EdsmVerificationMessage = message;
                    return;
                }

                SelectedCommander.EdsmCommanderName = nameToTest;
                SelectedCommander.EdsmApiKey = keyToTest;
                SelectedCommander.UseEDSM = true;

                // Persist UseEDSM = 1 and credentials to SQLite
                await OnSaveCommanderChanges();

                // Restore DataGrid selection and verification message after CommandersUpdated
                var refreshed = JournalCommanderViews?.FirstOrDefault(c => c.Id == selectedId);
                if (refreshed != null)
                {
                    SelectedCommander = refreshed;
                    SelectedCommander.EdsmVerificationMessage = message;
                }

                // Kick off background history sync if this is the active commander
                if (selectedId == settings.SelectedCommanderID)
                {
                    edsmLogProcessor.TriggerHistorySync(selectedId);
                }
            }
            finally
            {
                if (SelectedCommander != null)
                    SelectedCommander.IsVerifyingEdsm = false;
            }
        }

        private async Task OnSendEdsm()
        {
            if (SelectedCommander is { } commander && !await edsmLogProcessor.AskAsync(commander.Id))
                commander.EdsmVerificationMessage = Loc.Get("Enter and verify an EDSM API Key first.");
        }

        private async Task OnSendInara()
        {
            if (SelectedCommander is { } commander)
                commander.InaraVerificationMessage = await inaraLogProcessor.SendFleetAsync(commander.Id, x => commander.InaraVerificationMessage = x);
        }

        private void OnCopyWebAddress(object? obj) => ODMVVM.Helpers.OperatingSystem.SetStringToClipboard(webServer.GetShareUrl());

        private void OnOpenWebAddress(object? obj) => ODMVVM.Helpers.OperatingSystem.OpenUrl(webServer.GetShareUrl());
        #endregion

        private void OnCAPIStateChange(object? sender, State e)
        {
            Application.Current.Dispatcher.BeginInvoke(() =>
            {
                ((ODAsyncRelayCommand)CAPIButtonCommand).RaiseCanExecuteChanged();
                OnPropertyChanged(nameof(CAPIStatus));
                OnPropertyChanged(nameof(CAPIButtonText));
            });
        }

        private async Task ChangeJournalAge()
        {
            navigationService.NavigateTo<LoadingViewModel>();
            await journalManager.ChangeCommander();
            // OnStoreLive automatically navigates back to settings.CurrentViewModel (SettingsViewModel) once live
        }

        private async Task LoadCommanders()
        {
            var commanders = await databaseProvider.GetAllJournalCommanders(true);

            var vms = commanders.Where(x => x.MigratedTo < 0).Select(x => new JournalCommanderVM(x));

            JournalCommanderViews.ClearCollection();

            foreach (var commander in vms)
            {
                JournalCommanderViews.AddItem(commander);
            }
            EventServer.Commanders = JournalCommanderViews;
            EventServer.LoadCommanders();
            foreach (var commander in JournalCommanderViews)
            {
                commander.ReopenWindows = !settings.StartWithWindowsClosed.Contains(commander.Id);
                commander.MarkSaved();
                commander.PropertyChanged += OnCommanderPropertyChanged;
            }
            ((ODAsyncRelayCommand)SaveCommanderChanges).RaiseCanExecuteChanged();

            SelectedCommander = JournalCommanderViews.FirstOrDefault(x => x.Id == settings.SelectedCommanderID);
            OnPropertyChanged(nameof(SelectedCommander));
            OnPropertyChanged(nameof(JournalCommanderViews));
        }
    }
}