using ODEliteTracker.Models;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Notifications.Themes;
using ODEliteTracker.Services;
using ODEliteTracker.Themes;
using ODEliteTracker.Themes.Overlay;
using ODEliteTracker.ViewModels;
using ODEliteTracker.ViewModels.PopOuts;
using ODJournalDatabase.Database.DTOs;
using ODJournalDatabase.Database.Interfaces;
using ODMVVM.Events;
using ODMVVM.Navigation;
using ODMVVM.ViewModels;
using System.Collections.Concurrent;

namespace ODEliteTracker.Stores
{
    public sealed class SettingsStore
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
        public AppFont CurrentFont { get; set; } = AppFont.Exo2;
        public CustomThemeSettings CustomThemes { get; private set; } = new();
        /// <summary>Null when a built in theme is used.</summary>
        public CustomTheme? CurrentCustomTheme => CustomThemes.Themes.Find(x => x.Id == CustomThemes.Current);
        /// <summary>The colours of the theme the user has picked.</summary>
        public ThemePalette CurrentPalette => GetCurrentTheme().Palette;

        public IReadOnlyList<ThemeChoice> GetThemes() =>
            [.. Enum.GetValues<Theme>().Select(x => new ThemeChoice(x.ToString(), x, null)), .. CustomThemes.Themes.Select(GetChoice)];

        public ThemeChoice GetCurrentTheme() => CurrentCustomTheme is { } custom ? GetChoice(custom) : new(CurrentTheme.ToString(), CurrentTheme, null);

        private static ThemeChoice GetChoice(CustomTheme theme) => new(theme.Name, Theme.OD, theme);

        public void UseTheme(ThemeChoice theme)
        {
            CustomThemes.Current = theme.Custom?.Id;
            if (theme.Custom is null)
                CurrentTheme = theme.BuiltIn;
            themeManager.SetPalette(theme.Palette);
            themeManager.OnThemesChanged();
        }
        public JournalLogAge JournalAge { get; set; } = JournalLogAge.OneHundredEightyDays;
        public ODWindowPosition MainWindowPosition { get; set; } = new();
        public NotificationSettings NotificationSettings { get; set; } = NotificationSettings.GetDefault();
        public MassacreSettings MassacreSettings { get; set; } = MassacreSettings.GetDefault();
        public TradeSettings TradeSettings { get; set; } = TradeSettings.GetDefault();
        public MissionBoostSettings MissionBoostSettings { get; set; } = MissionBoostSettings.GetDefault();
        public StatusBarSettings StatusBarSettings { get; set; } = new();
        public ExplorationViewSettings ExplorationViewSettings { get; set; } = new();
        public ExoViewSettings ExoViewSettings { get; set; } = new();
        public BoxelMapSettings BoxelMapSettings { get; set; } = new();
        public ScreenshotSettings ScreenshotSettings { get; set; } = new();
        public WebServerSettings WebServerSettings { get; set; } = new();
        public HistoryViewSettings HistoryViewSettings { get; set; } = new();
        public EngineeringViewSettings EngineeringViewSettings { get; set; } = new();
        public ToolsViewSettings ToolsViewSettings { get; set; } = new();
        public SystemMapSettings SystemMapSettings { get; set; } = new();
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
        public SpanshRouteSettings SpanshRouteSettings { get; set; } = new();
        public AutoCopySettings AutoCopySettings { get; set; } = new();
        public FleetCarrierSettings FleetCarrierSettings { get; set; } = new();
        public List<Type> MenuButtons { get; set; } = [];
        public bool MinimizeToTray { get; set; }
        public ConcurrentDictionary<string, DateTime> InaraRateLimitsUtc { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        #region Persistance
        public void LoadSettings()
        {
            var settings = databaseProvider.GetAllSettings();

            if (settings != null && settings.Count != 0)
            {
                SelectedCommanderID = SettingsDTOHelpers.SettingsDtoToInt(settings.GetSettingDTO(nameof(SelectedCommanderID)));
                CurrentTheme = SettingsDTOHelpers.SettingDtoToEnum(settings.GetSettingDTO(nameof(CurrentTheme)), Theme.OD);
                CurrentFont = SettingsDTOHelpers.SettingDtoToEnum(settings.GetSettingDTO(nameof(CurrentFont)), AppFont.Exo2);
                CustomThemes = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(CustomThemes)), new CustomThemeSettings());
                UiScale = SettingsDTOHelpers.SettingsDtoToDouble(settings.GetSettingDTO(nameof(UiScale)), 1);
                ColonisationSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(ColonisationSettings)), ColonisationSettings);
                CurrentViewModel = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(CurrentViewModel)), typeof(ButtonAdderViewModel));
                BGSViewSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(BGSViewSettings)), new BGSViewSettings());
                PowerPlaySettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(PowerPlaySettings)), new PowerPlaySettings());
                JournalAge = SettingsDTOHelpers.SettingDtoToEnum(settings.GetSettingDTO(nameof(JournalAge)), JournalLogAge.OneHundredEightyDays);
                MainWindowPosition = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(MainWindowPosition)), MainWindowPosition);
                NotificationSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(NotificationSettings)), NotificationSettings.GetDefault());
                CarrierSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(CarrierSettings)), CarrierSettings.GetDefault());
                MassacreSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(MassacreSettings)), MassacreSettings.GetDefault());
                TradeSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(TradeSettings)), TradeSettings.GetDefault());
                MissionBoostSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(MissionBoostSettings)), MissionBoostSettings.GetDefault());
                PopOutParams = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(PopOutParams)), new Dictionary<int, List<PopOutParams>>());
                AdditionalWindowPositions = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(AdditionalWindowPositions)), new Dictionary<string, ODWindowPosition>());
                OverlaySettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(OverlaySettings)), OverlaySettings);
                SpanshRouteSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(SpanshRouteSettings)), SpanshRouteSettings);
                AutoCopySettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(AutoCopySettings)), new AutoCopySettings());
                StatusBarSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(StatusBarSettings)), StatusBarSettings);
                FleetCarrierSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(FleetCarrierSettings)), new FleetCarrierSettings());
                ExplorationViewSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(ExplorationViewSettings)), new ExplorationViewSettings());
                ExoViewSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(ExoViewSettings)), new ExoViewSettings());
                BoxelMapSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(BoxelMapSettings)), new BoxelMapSettings());
                WebServerSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(WebServerSettings)), new WebServerSettings());
                ScreenshotSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(ScreenshotSettings)), new ScreenshotSettings());
                HistoryViewSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(HistoryViewSettings)), new HistoryViewSettings());
                EngineeringViewSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(EngineeringViewSettings)), new EngineeringViewSettings());
                ToolsViewSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(ToolsViewSettings)), new ToolsViewSettings());
                SystemMapSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(SystemMapSettings)), new SystemMapSettings());
                MenuButtons = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(MenuButtons)), new List<Type>());
                MinimizeToTray = SettingsDTOHelpers.SettingsDtoToBool(settings.GetSettingDTO(nameof(MinimizeToTray)), false);
                InaraRateLimitsUtc = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(InaraRateLimitsUtc)), new ConcurrentDictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase));
            }

            //Apply Themes
            themeManager.SetPalette(CurrentPalette);
            themeManager.ApplyFont(CurrentFont);
            notificationTheme.SetTheme(NotificationSettings.CurrentTheme);
            overlayThemeManager.SetTheme(OverlaySettings.CurrentTheme);

            if (MainWindowPosition.IsZero)
            {
                ODWindowPosition.ResetWindowPosition(MainWindowPosition);
            }
        }

        public void SaveSettings()
        {
            var settings = new List<SettingsDTO>
            {
                //Just in case someone closes the app while scanning a new directory
                SettingsDTOHelpers.IntToSettingsDTO(nameof(SelectedCommanderID), SelectedCommanderID > 0 ? SelectedCommanderID : 0),
                SettingsDTOHelpers.EnumToSettingsDto(nameof(CurrentTheme), CurrentTheme),
                SettingsDTOHelpers.EnumToSettingsDto(nameof(CurrentFont), CurrentFont),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(CustomThemes), CustomThemes),
                SettingsDTOHelpers.DoubleToSettingsDTO(nameof(UiScale), UiScale),
                SettingsDTOHelpers.EnumToSettingsDto(nameof(JournalAge), JournalAge),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(CurrentViewModel), CurrentViewModel),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(ColonisationSettings), ColonisationSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(BGSViewSettings), BGSViewSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(PowerPlaySettings), PowerPlaySettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(MainWindowPosition), MainWindowPosition),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(NotificationSettings), NotificationSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(CarrierSettings), CarrierSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(MassacreSettings), MassacreSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(TradeSettings), TradeSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(MissionBoostSettings), MissionBoostSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(PopOutParams), PopOutParams),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(AdditionalWindowPositions), AdditionalWindowPositions),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(OverlaySettings), OverlaySettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(SpanshRouteSettings), SpanshRouteSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(AutoCopySettings), AutoCopySettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(StatusBarSettings), StatusBarSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(FleetCarrierSettings), FleetCarrierSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(ExplorationViewSettings), ExplorationViewSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(ExoViewSettings), ExoViewSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(BoxelMapSettings), BoxelMapSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(WebServerSettings), WebServerSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(ScreenshotSettings), ScreenshotSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(HistoryViewSettings), HistoryViewSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(EngineeringViewSettings), EngineeringViewSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(ToolsViewSettings), ToolsViewSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(SystemMapSettings), SystemMapSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(MenuButtons), MenuButtons),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(InaraRateLimitsUtc), InaraRateLimitsUtc),
                SettingsDTOHelpers.BoolToSettingsDTO(nameof(MinimizeToTray), MinimizeToTray),
            };

            databaseProvider.AddSettings(settings);
        }
        #endregion

        #region Popouts
        public List<PopOutParams> GetCommanderPopOutParams(int commanderId)
        {
            if (PopOutParams.TryGetValue(commanderId, out var outParams))
            {
                return outParams;
            }
            var list = new List<PopOutParams>();

            if (PopOutParams.TryAdd(commanderId, list))
            {
                return list;
            }
            return [];
        }

        public PopOutParams GetParams(PopOutViewModel popOut, int knownCount, int commanderId)
        {
            var popOutParams = GetCommanderPopOutParams(commanderId);

            var count = popOutParams.Count(x => x.Type == popOut.GetType());

            if (count == 0)
            {
                var ret = Models.Settings.PopOutParams.CreateParams(popOut, 1, true);
                popOutParams.Add(ret);
                return ret;
            }

            if (knownCount > 0)
            {
                var known = popOutParams.FirstOrDefault(x => x.Type == popOut.GetType() && x.Count == knownCount);

                if (known != null)
                {
                    return known;
                }
            }
            var haveParams = popOutParams.FirstOrDefault(x => x.Type == popOut.GetType() && x.Active == false);

            if (haveParams != null)
            {
                haveParams.Active = true;
                return haveParams;
            }

            haveParams = Models.Settings.PopOutParams.CreateParams(popOut, count + 1, true);
            popOutParams.Add(haveParams);
            PopOutParams.TryAdd(commanderId, popOutParams);
            return haveParams;
        }

        public void SaveParams(PopOutViewModel popOut, bool active, int commanderId)
        {
            var popOutParams = GetCommanderPopOutParams(commanderId);

            var known = popOutParams.FirstOrDefault(x => x.Type == popOut.GetType() && x.Count == popOut.Count);

            if (known != null)
            {
                known.UpdateParams(popOut, active);
                return;
            }

            known = Models.Settings.PopOutParams.CreateParams(popOut, popOut.Count, active);
            popOutParams.Add(known);
            PopOutParams.TryAdd(commanderId, popOutParams);
        }

        public ODEventHandler OnSystemGridSettingsUpdatedEvent = new();
        internal void OnSystemGridSettingsUpdated()
        {
            OnSystemGridSettingsUpdatedEvent?.Invoke(this, EventArgs.Empty);
        }
        #endregion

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

        internal ODWindowPosition GetAdditionWindowPostion(string? v)
        {
            if (string.IsNullOrEmpty(v))
                return new();
            if (AdditionalWindowPositions.TryGetValue(v, out var position))
            {
                return position;
            }
            ;

            var pos = new ODWindowPosition();
            ODWindowPosition.ResetWindowPosition(pos);
            AdditionalWindowPositions.TryAdd(v, pos);
            return pos;
        }
    }
}