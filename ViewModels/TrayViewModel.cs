using ODEliteTracker.Localisation;
using ODEliteTracker.Stores;
using ODEliteTracker.Views;
using ODEliteTracker.WebServer;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Windows;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels
{
    public sealed class TrayViewModel : ODObservableObject
    {
        private readonly MainWindow mainWindow;
        private readonly SettingsStore settings;
        private readonly WebServerService webServer;
        private readonly MainViewModel mainViewModel;

        public TrayViewModel(MainWindow mainWindow, SettingsStore settings, WebServerService webServer, MainViewModel mainViewModel)
        {
            this.mainViewModel = mainViewModel;
            // The first time the web server is enabled it loads stores behind the loading view, so wait until the UI is enabled
            mainViewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.UiEnabled))
                    OnPropertyChanged(nameof(CanToggleWebServer));
            };
            this.mainWindow = mainWindow;
            this.settings = settings;
            this.webServer = webServer;
            webServer.StateChanged += (_, _) => 
            {
                OnPropertyChanged(nameof(WebServerEnabled));
                OnPropertyChanged(nameof(WebServerAllowLan));
                OnPropertyChanged(nameof(WebServerHeader));
            };

            ShowWindowCommand = new ODRelayCommand(OnShowWindow, (_) => mainWindow.WindowState == WindowState.Minimized);
            ExitAppCommand = new ODRelayCommand(OnExitApp);
            ResetWindowPositionCommand = new ODRelayCommand(OnResetWindowPosition);
            CopyWebAddressCommand = new ODRelayCommand(OnCopyWebAddress, (_) => webServer.IsRunning);
            OpenWebAddressCommand = new ODRelayCommand(OnOpenWebAddress, (_) => webServer.IsRunning);
        }

        public ICommand ShowWindowCommand { get; }
        public ICommand ExitAppCommand { get; }
        public ICommand ResetWindowPositionCommand { get; }
        public ICommand CopyWebAddressCommand { get; }
        public ICommand OpenWebAddressCommand { get; }

        public bool CanToggleWebServer => mainViewModel.UiEnabled;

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

        public string WebServerHeader => webServer.LastError is { } err
            ? Loc.Format($"Web Server (failed: {err})")
            : Loc.Get("Web Server");

        public bool MinimizeToTray
        {
            get => settings.MinimizeToTray;
            set
            {
                settings.MinimizeToTray = value;
                OnPropertyChanged(nameof(MinimizeToTray));
            }
        }
        public string TaskBarToolTip => $"OD Elite Tracker {App.AppVersion}";

        private void OnCopyWebAddress(object? obj) => ODMVVM.Helpers.OperatingSystem.SetStringToClipboard(webServer.GetShareUrl());

        private void OnOpenWebAddress(object? obj) => ODMVVM.Helpers.OperatingSystem.OpenUrl(webServer.GetShareUrl());

        private void OnShowWindow(object? obj)
        {
            mainWindow.Show();
            if (mainWindow.WindowState == WindowState.Minimized)
            {
                mainWindow.WindowState = WindowState.Normal;
            }
            mainWindow.Activate();
        }

        private void OnResetWindowPosition(object? obj)
        {
            mainWindow.WindowState = settings.MainWindowPosition.State;
            ODWindowPosition.ResetWindowPosition(settings.MainWindowPosition);
        }

        private void OnExitApp(object? obj)
        {
            Application.Current.Shutdown();
        }
    }
}