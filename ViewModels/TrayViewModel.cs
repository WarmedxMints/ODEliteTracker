using ODEliteTracker.Stores;
using ODEliteTracker.Views;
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

        public TrayViewModel(MainWindow mainWindow, SettingsStore settings)
        {
            this.mainWindow = mainWindow;
            this.settings = settings;

            ShowWindowCommand = new ODRelayCommand(OnShowWindow, (_) => mainWindow.WindowState == WindowState.Minimized);
            ExitAppCommand = new ODRelayCommand(OnExitApp);
            ResetWindowPositionCommand = new ODRelayCommand(OnResetWindowPosition);
        }       

        public ICommand ShowWindowCommand { get; }
        public ICommand ExitAppCommand { get; }
        public ICommand ResetWindowPositionCommand { get; }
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
