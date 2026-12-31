using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Themes;
using ODEliteTracker.ViewModels;
using ODJournalDatabase.Database.DTOs;
using ODMVVM.ViewModels;
using System.Collections.Concurrent;

namespace ODEliteTracker.Stores
{
    public sealed partial class SettingsStore
    {
        public void LoadSettings()
        {
            var settings = databaseProvider.GetAllSettings();

            if (settings != null && settings.Count != 0)
            {
                SelectedCommanderID = SettingsDTOHelpers.SettingsDtoToInt(settings.GetSettingDTO(nameof(SelectedCommanderID)));
                CurrentTheme = SettingsDTOHelpers.SettingDtoToEnum(settings.GetSettingDTO(nameof(CurrentTheme)), Theme.OD);
                CurrentFont = SettingsDTOHelpers.SettingDtoToEnum(settings.GetSettingDTO(nameof(CurrentFont)), AppFont.Exo2);
                FontSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(FontSettings)), new FontSettings());
                CurrentLanguage = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(CurrentLanguage)), Language.English.Code);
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
                OpenAdditionalWindows = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(OpenAdditionalWindows)), new Dictionary<int, List<string>>());
                StartWithWindowsClosed = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(StartWithWindowsClosed)), new HashSet<int>());
                OverlaySettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(OverlaySettings)), OverlaySettings);
                SpanshRouteSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(SpanshRouteSettings)), SpanshRouteSettings);
                AutoCopySettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(AutoCopySettings)), new AutoCopySettings());
                StatusBarSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(StatusBarSettings)), StatusBarSettings);
                FleetCarrierSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(FleetCarrierSettings)), new FleetCarrierSettings());
                ExplorationViewSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(ExplorationViewSettings)), new ExplorationViewSettings());
                ExoViewSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(ExoViewSettings)), new ExoViewSettings());
                BoxelMapSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(BoxelMapSettings)), new BoxelMapSettings());
                WebServerSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(WebServerSettings)), new WebServerSettings());
                EventServerSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(EventServerSettings)), new EventServerSettings());
                ScreenshotSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(ScreenshotSettings)), new ScreenshotSettings());
                HistoryViewSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(HistoryViewSettings)), new HistoryViewSettings());
                EngineeringViewSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(EngineeringViewSettings)), new EngineeringViewSettings());
                ToolsViewSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(ToolsViewSettings)), new ToolsViewSettings());
                MiningViewSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(MiningViewSettings)), new MiningViewSettings());
                SystemMapSettings = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(SystemMapSettings)), new SystemMapSettings());
                SystemMapSettings.UpdateDefaults();
                Controls.Stacked.Sizes = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO("StackedSizes"), new Dictionary<string, List<System.Windows.GridLength>>());
                MenuButtons = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(MenuButtons)), new List<Type>());
                OdExplorerImportOffered = SettingsDTOHelpers.SettingsDtoToBool(settings.GetSettingDTO(nameof(OdExplorerImportOffered)), false);
                LogAgeKeptFor = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(LogAgeKeptFor)), new HashSet<int>());
                MinimizeToTray = SettingsDTOHelpers.SettingsDtoToBool(settings.GetSettingDTO(nameof(MinimizeToTray)), false);
                InaraRateLimitsUtc = SettingsDTOHelpers.SettingDtoToObject(settings.GetSettingDTO(nameof(InaraRateLimitsUtc)), new ConcurrentDictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase));
            }

            //Apply Themes
            themeManager.SetPalette(CurrentPalette);
            Loc.SetLanguage(CurrentLanguage);
            ApplyFont();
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
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(FontSettings), FontSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(CurrentLanguage), CurrentLanguage),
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
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(OpenAdditionalWindows), OpenAdditionalWindows),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(StartWithWindowsClosed), StartWithWindowsClosed),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(OverlaySettings), OverlaySettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(SpanshRouteSettings), SpanshRouteSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(AutoCopySettings), AutoCopySettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(StatusBarSettings), StatusBarSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(FleetCarrierSettings), FleetCarrierSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(ExplorationViewSettings), ExplorationViewSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(ExoViewSettings), ExoViewSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(BoxelMapSettings), BoxelMapSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(WebServerSettings), WebServerSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(EventServerSettings), EventServerSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(ScreenshotSettings), ScreenshotSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(HistoryViewSettings), HistoryViewSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(EngineeringViewSettings), EngineeringViewSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(ToolsViewSettings), ToolsViewSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(MiningViewSettings), MiningViewSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(SystemMapSettings), SystemMapSettings),
                SettingsDTOHelpers.ObjectToJsonStringDto("StackedSizes", Controls.Stacked.Sizes),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(MenuButtons), MenuButtons),
                SettingsDTOHelpers.ObjectToJsonStringDto(nameof(InaraRateLimitsUtc), InaraRateLimitsUtc),
                SettingsDTOHelpers.BoolToSettingsDTO(nameof(MinimizeToTray), MinimizeToTray),
            };

            databaseProvider.AddSettings(settings);
        }
    }
}
