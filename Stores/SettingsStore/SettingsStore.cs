using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Notifications.Themes;
using ODEliteTracker.Services;
using ODEliteTracker.Themes;
using ODEliteTracker.Themes.Overlay;
using ODEliteTracker.ViewModels;
using ODJournalDatabase.Database.DTOs;
using ODJournalDatabase.Database.Interfaces;
using ODMVVM.Events;
using ODMVVM.Navigation;
using ODMVVM.ViewModels;
using System.Collections.Concurrent;

namespace ODEliteTracker.Stores
{
    public sealed partial class SettingsStore
    {
        public SettingsStore(IODDatabaseProvider databaseProvider,
                             ThemeManager themeManager,
                             NavigationService navigationService,
                             NotificationThemeManager notificationTheme,
                             OverlayThemeManager overlayThemeManager)
        {
            this.databaseProvider = databaseProvider;
            this.themeManager = themeManager;
            this.navigationService = navigationService;
            this.notificationTheme = notificationTheme;
            this.overlayThemeManager = overlayThemeManager;
            this.navigationService.CurrentViewChanged += NavigationService_CurrentViewChanged;
        }

        private readonly IODDatabaseProvider databaseProvider;
        private readonly ThemeManager themeManager;
        private readonly IODNavigationService navigationService;
        private readonly NotificationThemeManager notificationTheme;
        private readonly OverlayThemeManager overlayThemeManager;

        public int SelectedCommanderID { get; set; } = 0;
        public Type CurrentViewModel { get; set; } = typeof(ButtonAdderViewModel);
        public Theme CurrentTheme { get; set; } = Theme.OD;
        public AppFont CurrentFont { get; private set; } = AppFont.Exo2;
        public FontSettings FontSettings { get; private set; } = new();
        /// <summary>The code of the language the app is shown in.</summary>
        public string CurrentLanguage { get; set; } = Language.English.Code;
        public CustomThemeSettings CustomThemes { get; private set; } = new();

        public JournalLogAge JournalAge { get; set; } = JournalLogAge.OneHundredEightyDays;
        public ODWindowPosition MainWindowPosition { get; set; } = new();
        public NotificationSettings NotificationSettings { get; set; } = NotificationSettings.GetDefault();
        public MassacreSettings MassacreSettings { get; set; } = MassacreSettings.GetDefault();
        public TradeSettings TradeSettings { get; set; } = TradeSettings.GetDefault();
        public MissionBoostSettings MissionBoostSettings { get; set; } = MissionBoostSettings.GetDefault();
        public StatusBarSettings StatusBarSettings { get; set; } = new();
        public ExplorationViewSettings ExplorationViewSettings { get; set; } = new();
        public ExoViewSettings ExoViewSettings { get; set; } = new();
        /// <summary>The system map can be open in another window</summary>
        public event EventHandler? ShowBaseExoValuesChanged;
        public void SetShowBaseExoValues(bool value)
        {
            ExoViewSettings.ShowBaseValues = value;
            ShowBaseExoValuesChanged?.Invoke(this, EventArgs.Empty);
        }
        public BoxelMapSettings BoxelMapSettings { get; set; } = new();
        public ScreenshotSettings ScreenshotSettings { get; set; } = new();
        public WebServerSettings WebServerSettings { get; set; } = new();
        public EventServerSettings EventServerSettings { get; set; } = new();
        public HistoryViewSettings HistoryViewSettings { get; set; } = new();
        public EngineeringViewSettings EngineeringViewSettings { get; set; } = new();
        public ToolsViewSettings ToolsViewSettings { get; set; } = new();
        public MiningViewSettings MiningViewSettings { get; set; } = new();
        public SystemMapSettings SystemMapSettings { get; set; } = new();
        /// <summary>Whether importing from OD Explorer has been offered at start up. It is only asked once.</summary>
        public bool OdExplorerImportOffered { get; private set; }
        /// <summary>Commanders who said to leave Log Age as it is when it hides everything they have</summary>
        public HashSet<int> LogAgeKeptFor { get; private set; } = [];

        // Saved straight away, or they would be asked again if the app didn't close normally
        public void SetOdExplorerImportOffered(bool offered)
        {
            OdExplorerImportOffered = offered;
            databaseProvider.AddSetting(SettingsDTOHelpers.BoolToSettingsDTO(nameof(OdExplorerImportOffered), offered));
        }

        public void SetLogAgeKeptFor(IEnumerable<int> commanders)
        {
            LogAgeKeptFor = [.. commanders];
            databaseProvider.AddSetting(SettingsDTOHelpers.ObjectToJsonStringDto(nameof(LogAgeKeptFor), LogAgeKeptFor));
        }

        public DateTime JournalAgeDateTime
        {
            get
            {
                return JournalAge switch
                {
                    JournalLogAge.All => new DateTime(2014, 12, 16),
                    JournalLogAge.SevenDays => DateTime.UtcNow.AddDays(-7),
                    JournalLogAge.ThirtyDays => DateTime.UtcNow.AddDays(-30),
                    JournalLogAge.SixtyDays => DateTime.UtcNow.AddDays(-60),
                    JournalLogAge.OneHundredEightyDays => DateTime.UtcNow.AddDays(-180),
                    _ => DateTime.UtcNow.AddYears(-((int)JournalAge - 4)),
                };
            }
        }
        public double UiScale { get; set; } = 1;
        public BGSViewSettings BGSViewSettings { get; internal set; } = new();
        public PowerPlaySettings PowerPlaySettings { get; internal set; } = new();
        public ColonisationSettings ColonisationSettings { get; internal set; } = new();
        public CarrierSettings CarrierSettings { get; internal set; } = new();
        public OverlaySettings OverlaySettings { get; internal set; } = new();
        public Dictionary<int, List<PopOutParams>> PopOutParams { get; set; } = [];
        public Dictionary<string, ODWindowPosition> AdditionalWindowPositions { get; set; } = [];
        /// <summary>The views each commander has open in additional windows, by type name without the app's version.</summary>
        public Dictionary<int, List<string>> OpenAdditionalWindows { get; private set; } = [];
        /// <summary>Commanders who start with their overlays and additional windows closed</summary>
        public HashSet<int> StartWithWindowsClosed { get; private set; } = [];
        public SpanshRouteSettings SpanshRouteSettings { get; set; } = new();
        public AutoCopySettings AutoCopySettings { get; set; } = new();
        public FleetCarrierSettings FleetCarrierSettings { get; set; } = new();
        public List<Type> MenuButtons { get; set; } = [];
        public bool MinimizeToTray { get; set; }
        public ConcurrentDictionary<string, DateTime> InaraRateLimitsUtc { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public ODEventHandler OnSystemGridSettingsUpdatedEvent = new();
        internal void OnSystemGridSettingsUpdated()
        {
            OnSystemGridSettingsUpdatedEvent?.Invoke(this, EventArgs.Empty);
        }

        private void NavigationService_CurrentViewChanged(object? sender, ODViewModel? e)
        {
            if (e == null)
            {
                return;
            }
            // Nobody wants to start in the themes
            if (e is not LoadingViewModel and not ThemesViewModel)
            {
                CurrentViewModel = e.GetType();
            }
        }
    }
}