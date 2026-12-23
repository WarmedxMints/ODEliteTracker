using ODEliteTracker.Themes;
using System.Collections.Concurrent;

namespace ODEliteTracker.Stores
{
    public sealed partial class SettingsStore
    {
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
    }
}
