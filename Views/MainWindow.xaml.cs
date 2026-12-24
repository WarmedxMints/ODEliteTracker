using ODEliteTracker.Localisation;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels;
using ODMVVM.Services.MessageBox;
using ODMVVM.Utils;
using ODMVVM.Views;
using System.Windows;

namespace ODEliteTracker.Views
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : ODWindowBase
    {
        private bool loaded;
        private bool _isClosingComplete = false;
        private readonly SettingsStore settings;
        private readonly TaskbarNofiticationService taskbarNofitication;

        public MainWindow(NavigationService oDNavigationService, SettingsStore settings, MainViewModel model, TaskbarNofiticationService taskbarNofitication)
        {
            InitializeComponent();
            DataContext = model;
            NavView.AssignNavigation(oDNavigationService);
            Loaded += MainWindow_Loaded;
            Closing += MainWindow_Closing;
            this.settings = settings;
            this.taskbarNofitication = taskbarNofitication;

            OnWindowPositionReset(null, EventArgs.Empty);

            SourceInitialized += OnSourceInitialized;
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            SourceInitialized -= OnSourceInitialized;

            if (settings.MainWindowPosition.State == WindowState.Maximized)
            {
                WindowState = WindowState.Maximized;
            }
        }

        private async void MainWindow_Loaded(object sender, System.Windows.RoutedEventArgs e)
        {
            if (DataContext is MainViewModel viewModel)
            {
                viewModel.JournalManager.CAPIErrorMessage += JournalManager_CAPIErrorMessage;
                WindowState = viewModel.WindowPosition.State;
                base.WindowBase_Loaded(sender, e);
                viewModel.WindowPositionReset += OnWindowPositionReset;
                await viewModel.Initialise(this);

                if (!IsOnScreen())
                {
                    viewModel.ResetWindowPositionCommand.Execute(this);
                }

                if (WindowState == WindowState.Minimized && settings.MinimizeToTray)
                {
                    taskbarNofitication.ShowNotification(Loc.Get("Minimised To Tray"), Loc.Get("OD Elite Tracker has been minimised to the tray"));
                }
            }

            loaded = true;
        }

        private void JournalManager_CAPIErrorMessage(object? sender, string e)
        {
            Application.Current.Dispatcher.BeginInvoke(() =>
            {
                ODDialogService.ShowWithOwnerNonBlocking(this, Loc.Get("CAPI Error"), e);
            });
        }

        private async void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            // Second pass after OnCloseAsync finishes: let the window close normally
            if (_isClosingComplete)
                return;

            // First pass: cancel immediate close so ClosingView stays visible
            e.Cancel = true;

            // Capture window bounds immediately before anything changes
            Rect bounds = WindowState == WindowState.Maximized ? RestoreBounds : new Rect(Left, Top, Width, Height);
            settings.MainWindowPosition.Left = bounds.Left;
            settings.MainWindowPosition.Top = bounds.Top;
            settings.MainWindowPosition.Width = bounds.Width;
            settings.MainWindowPosition.Height = bounds.Height;
            settings.MainWindowPosition.State = WindowState;

            if (DataContext is MainViewModel viewModel)
            {
                await viewModel.OnCloseAsync();
            }

            _isClosingComplete = true;
            Close(); // Triggers MainWindow_Closing a second time, which now returns immediately and closes
        }

        private void OnWindowPositionReset(object? sender, EventArgs e)
        {
            var positon = settings.MainWindowPosition;

            Left = positon.Left;
            Top = positon.Top;
            Width = positon.Width;
            Height = positon.Height;
            WindowState = WindowState.Normal;
        }

        protected override void StateChangeRaised(object? sender, EventArgs e)
        {
            if (loaded && DataContext is MainViewModel vm)
            {
                vm.WindowPosition.State = WindowState;
            }

            if (WindowState == WindowState.Minimized && settings.MinimizeToTray)
            {
                taskbarNofitication.ShowNotification(Loc.Get("Minimised To Tray"), Loc.Get("OD Elite Tracker has been minimised to the tray"));
                Hide();
            }
            base.StateChangeRaised(sender, e);
        }

        private bool IsOnScreen()
        {
            return ODMVVM.Helpers.ScreenHelper.IsOnAnyScreen(new Rect(Left, Top, Width, Height));
        }
    }
}