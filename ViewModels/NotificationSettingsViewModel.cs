using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Notifications.Themes;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Notifications;
using ODEliteTracker.Views;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Windows.Input;
using ToastNotifications.Position;

namespace ODEliteTracker.ViewModels
{
    public sealed class NotificationSettingsViewModel : ODViewModel
    {
        public override string ToString()
        {
            return Loc.Get("Notification Settings");
        }

        public override bool IsLive => true;

        public NotificationSettingsViewModel(SettingsStore settings, NotificationService notificationService, NotificationThemeManager themeManager, MainWindow window)
        {
            this.settings = settings;
            this.notificationService = notificationService;
            this.themeManager = themeManager;
            this.window = window;
            NotificationSettings = new(settings.NotificationSettings);

            ChangeNotificationSize = new ODRelayCommand<NotificationSize>(OnChangeSize, (size) => size != NotificationSettings.Size);
            ChangeNotificationPos = new ODRelayCommand<Corner>(OnChangePos, (pos) => pos != NotificationSettings.DisplayRegion);
            ChangeNotificationPlacement = new ODRelayCommand<NotificationPlacement>(OnChangePosition);
            TestNotificationCommand = new ODRelayCommand(OnTestNotification);
            SetNotificationDefaults = new ODRelayCommand(OnSetNotificationDefaults, (_) => !NotificationSettings.Default);
            SaveSettings = new ODRelayCommand(OnSaveSettings, (_) => NotificationSettings.Modified);
            SetTheme = new ODRelayCommand<NotificationTheme>(OnSetTheme);
            SetOptions = new ODRelayCommand<NotificationOptions>(OnSetOptions);
            SetBodyNotificationsCommand = new ODRelayCommand<BodyNotification>(SetBodyNotifications);
            SetExoNotificationsCommand = new ODRelayCommand<ExoNotificationOptions>(SetExoNotifications);
        }

        private readonly SettingsStore settings;
        private readonly NotificationService notificationService;
        private readonly NotificationThemeManager themeManager;
        private readonly MainWindow window;

        public NotificationSettingsVM NotificationSettings { get; set; }

        public ICommand ChangeNotificationSize { get; }
        public ICommand ChangeNotificationPos { get; }
        public ICommand ChangeNotificationPlacement { get; }
        public ICommand TestNotificationCommand { get; }
        public ICommand SetNotificationDefaults { get; }
        public ICommand SaveSettings { get; }
        public ICommand SetTheme { get; }
        public ICommand SetOptions { get; }
        public ICommand SetBodyNotificationsCommand { get; }
        public ICommand SetExoNotificationsCommand { get; }
        public ExplorationViewSettings ViewSettings => settings.ExplorationViewSettings;
        public BodyNotification BodyNoticiations
        {
            get => settings.ExplorationViewSettings.BodyNotificationOptions.BodyNotifications;
            set
            {
                settings.ExplorationViewSettings.BodyNotificationOptions.BodyNotifications = value;
                OnPropertyChanged(nameof(BodyNoticiations));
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

        public CodexEntryHistory CodexRegion
        {
            get => settings.ExoViewSettings.CodexEntryHistory;
            set
            {
                settings.ExoViewSettings.CodexEntryHistory = value;
                OnPropertyChanged(nameof(CodexRegion));
            }
        }

        private void OnChangeSize(NotificationSize size)
        {
            NotificationSettings.Size = size;
        }

        private void OnChangePos(Corner corner)
        {
            NotificationSettings.DisplayRegion = corner;
        }

        private void OnChangePosition(NotificationPlacement position)
        {
            NotificationSettings.Placement = position;
        }

        private void OnTestNotification(object? obj)
        {
            var settings = NotificationSettings.ToSettings();
            notificationService.ShowTestNotification(settings);
        }

        private void OnSetNotificationDefaults(object? obj)
        {
            NotificationSettings.SetDefault();
            themeManager.SetTheme(NotificationSettings.CurrentTheme);
        }

        private void OnSaveSettings(object? obj)
        {
            NotificationSettings.UpdateSaveSettings();
            var notificationSettings = NotificationSettings.ToSettings();
            notificationService.UpdateNotificationSettings(notificationSettings, window);
            settings.SaveSettings();
        }

        private void OnSetTheme(NotificationTheme theme)
        {
            themeManager.SetTheme(theme);
            NotificationSettings.CurrentTheme = theme;
        }

        private void OnSetOptions(NotificationOptions options)
        {
            if (NotificationSettings.Options.HasFlag(options))
            {
                NotificationSettings.Options &= ~options;
                return;
            }

            NotificationSettings.Options |= options;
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

        public override void Dispose()
        {
            // If settings haven't been saved, reset back to the original settings
            if (NotificationSettings.Modified)
            {
                notificationService.UpdateNotificationSettings(settings.NotificationSettings, window);
                themeManager.SetTheme(settings.NotificationSettings.CurrentTheme);
            }
        }
    }
}