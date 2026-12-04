using ODCapi.Services;
using ODEliteTracker.Models;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.Themes;
using ODEliteTracker.ViewModels.Dialogs;
using ODEliteTracker.ViewModels.ModelViews;
using ODEliteTracker.Views.Dialogs;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Commands;
using ODMVVM.Extensions;
using ODMVVM.Services.MessageBox;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels
{
    public sealed class SettingsViewModel : ODViewModel
    {
        public override string ToString()
        {
            return "Settings View";
        }

        public SettingsViewModel(ThemeManager themeManager,
                                 SettingsStore setting,
                                 NavigationService navigationService,
                                 IODDatabaseProvider databaseProvider,
                                 IManageJournalEvents journalManager,
                                 CAPIService capiService,
                                 MainViewModel mainViewModel)
        {
            this.themeManager = themeManager;
            this.setting = setting;
            this.navigationService = navigationService;
            this.databaseProvider = databaseProvider;
            this.journalManager = journalManager;
            this.capiService = capiService;
            this.mainViewModel = mainViewModel;

            OpenUrlCommand = new ODRelayCommand<string>(OpenUrl);

            MigrateComannder = new ODRelayCommand(OnMigrate);
            ChangeJourneyDirectoryCommand = new ODRelayCommand(OnChangeJournalDirectory, (_) => SelectedCommander != null && SelectedCommander?.Id != setting.SelectedCommanderID);
            SaveCommanderChanges = new ODAsyncRelayCommand(OnSaveCommanderChanges, () => SelectedCommander != null);
            ReadNewDirectoryCommand = new ODAsyncRelayCommand(OnReadNewDirectory);
            DeleteCommander = new ODAsyncRelayCommand<Window?>(OnDeleteCommander, (_) => SelectedCommander?.Id != setting.SelectedCommanderID);
            ResetDataBaseCommand = new ODAsyncRelayCommand<Window?>(OnResetDataBase);
            CAPIButtonCommand = new ODAsyncRelayCommand(OnCAPIButtonPressed, () => CAPISate != State.AwaitingCallback);

            this.capiService.StateChange += OnCAPIStateChange;
            _ = LoadCommanders();
            OnModelLive(true);
        }

        public override void Dispose()
        {
            this.capiService.StateChange -= OnCAPIStateChange;
        }

        private readonly ThemeManager themeManager;
        private readonly SettingsStore setting;
        private readonly NavigationService navigationService;
        private readonly IODDatabaseProvider databaseProvider;
        private readonly IManageJournalEvents journalManager;
        private readonly CAPIService capiService;
        private readonly MainViewModel mainViewModel;

        public override bool IsLive => true;

        private State CAPISate => capiService.CurrentState;
        public string CAPIStatus => capiService.CurrentState switch
        {
             State.AwaitingCallback => "Awaiting CallBack",
             State.Authorised => $"CMDR {capiService.CommanderName}\nLogged In",
             State.NotAuthorised => "Authorisation Failed",
             _ => "Logged Out",
        };
         
        public string CAPIButtonText => capiService.CurrentState switch
        {            
            State.Authorised => "Log Out",
            _ => "Log In",
        };

        public Theme CurrentTheme
        {
            get => setting.CurrentTheme;
            set
            {
                setting.CurrentTheme = value;
                themeManager.SetTheme(value);
                OnPropertyChanged(nameof(CurrentTheme));
            }
        }
        
        public AppFont CurrentFont
        {
            get => setting.CurrentFont;
            set
            {
                setting.CurrentFont = value;
                themeManager.ApplyFont(value);
                OnPropertyChanged(nameof(CurrentFont));
            }
        }
        public JournalLogAge LogAge
        {
            get
            {
                return setting.JournalAge;
            }
            set
            {
                setting.JournalAge = value;
                _ = ChangeJournalAge();
            }
        }

        public SystemWebSite SystemPreference
        {
            get => setting.StatusBarSettings.SystemSitePreference;
            set
            {
                setting.StatusBarSettings.SystemSitePreference = value;
                OnPropertyChanged(nameof(SystemPreference));
            }
        }
        public SystemWebSite StationBodyPreference
        {
            get => setting.StatusBarSettings.StationBodyPreference;
            set
            {
                setting.StatusBarSettings.StationBodyPreference = value;
                OnPropertyChanged(nameof(StationBodyPreference));
            }
        }
        public ShipyardWebSite ShipyardPrefence
        {
            get => setting.StatusBarSettings.ShipyardPreference;
            set
            {
                setting.StatusBarSettings.ShipyardPreference = value;
                OnPropertyChanged(nameof(ShipyardPrefence));
            }
        }

        public bool MinimiseToTray
        {
            get => setting.MinimizeToTray;
            set
            {
                setting.MinimizeToTray = value;
                OnPropertyChanged(nameof(MinimiseToTray));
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
                OnPropertyChanged(nameof(SelectedCommander));
            }
        }

        #region Commands
        public ICommand OpenUrlCommand { get; }
        public ICommand MigrateComannder { get; }
        public ICommand ChangeJourneyDirectoryCommand { get; }
        public ICommand SaveCommanderChanges { get; }
        public ICommand DeleteCommander { get; }
        public ICommand ReadNewDirectoryCommand { get; }
        public ICommand ResetDataBaseCommand { get; }
        public ICommand CAPIButtonCommand { get; }
        #endregion

        #region Command Methods
        private async Task OnCAPIButtonPressed()
        {
            var activeCommander = JournalCommanderViews.FirstOrDefault(x => x.Id == setting.SelectedCommanderID);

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
                SelectedCommander.LastFile = string.Empty;
                _= OnSaveCommanderChanges();
            }
        }

        private void OnMigrate(object? obj)
        {
            var currentCommander = databaseProvider.GetCommander(setting.SelectedCommanderID);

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
                _= mainViewModel.UpdateCommanders();
                return;
            }
        }

        private async Task OnDeleteCommander(Window? window)
        {
            if (SelectedCommander is null)
                return;

            var result = ODDialogService.ShowWithOwner(window, "Delete CMDR?", $"Delete CMDR {SelectedCommander.Name}?", MessageBoxButton.OKCancel);

            if (result == MessageBoxResult.OK)
            {
                navigationService.NavigateTo<LoadingViewModel>();
                await Task.Factory.StartNew(() => databaseProvider.DeleteCommander(SelectedCommander.Id)).ConfigureAwait(true);
                await journalManager.UpdateCommanders();
                navigationService.NavigateTo<SettingsViewModel>();
            }
        }

        private async Task OnReadNewDirectory()
        {
            var directory = ODDialogService.DirectorySelectDialog();

            if (string.IsNullOrEmpty(directory) == false)
            {
                navigationService.NavigateTo<LoadingViewModel>();
                await journalManager.ReadNewDirectory(directory);
                navigationService.NavigateTo<SettingsViewModel>();
            }
        }

        private async Task OnSaveCommanderChanges()
        {
            if (JournalCommanderViews == null || JournalCommanderViews.Count == 0)
                return;

            foreach (var commander in JournalCommanderViews)
            {
                databaseProvider.AddCommander(new(commander.Id, commander.Name, commander.JournalPath, commander.LastFile, commander.IsHidden, commander.UseCAPI, commander.MigratedTo), true, true);
            }
            await journalManager.UpdateCommanders();
        }

        private async Task OnResetDataBase(Window? window)
        {
            var dialog = ODDialogService.ShowWithOwner(window, "Reset Database?", "This will delete all commanders and their records.\nAre you sure?", MessageBoxButton.YesNo);

            if (dialog == MessageBoxResult.No)
                return;

            JournalCommanderViews.ClearCollection();
            SelectedCommander = null;
            OnPropertyChanged(nameof(JournalCommanderViews));
            OnPropertyChanged(nameof(SelectedCommander));
            setting.SelectedCommanderID = 0;
            navigationService.NavigateTo<LoadingViewModel>();
            if(navigationService.CurrentView is LoadingViewModel viewModel)
            {
                viewModel.StatusText = "Resetting Database...";
                await journalManager.ResetDatabase();
            }
            navigationService.NavigateTo<SettingsViewModel>();
        }
        #endregion

        private void OnCAPIStateChange(object? sender, State e)
        {
            Application.Current.Dispatcher.Invoke(() =>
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
            navigationService.NavigateTo<SettingsViewModel>();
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

            SelectedCommander = JournalCommanderViews.FirstOrDefault(x => x.Id == setting.SelectedCommanderID);
            OnPropertyChanged(nameof(SelectedCommander));
            OnPropertyChanged(nameof(JournalCommanderViews));
        }
    }
}
