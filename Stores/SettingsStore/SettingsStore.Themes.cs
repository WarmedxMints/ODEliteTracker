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

        /// <summary>The last of our own that was picked, if the installed one has gone. It is still remembered in case it comes back.</summary>
        public FontChoice GetCurrentFont() =>
            FontSettings.Installed is { } name && FontChoice.IsInstalled(name) ? new(name, null) : FontChoice.Get(CurrentFont);

        public void UseFont(FontChoice font)
        {
            FontSettings.Installed = font.BuiltIn is null ? font.Name : null;
            if (font.BuiltIn is { } builtIn)
                CurrentFont = builtIn;
            ApplyFont();
        }

        /// <summary>Changes the sizes of the font in use, or puts them back when null.</summary>
        public void UseFontSizes(FontSizes? sizes)
        {
            var font = themeManager.FontInUse;
            if (sizes is null || sizes == FontSizes.GetDefault(font))
                FontSettings.Sizes.Remove(font.Name);
            else
                FontSettings.Sizes[font.Name] = sizes;
            ApplyFont();
        }

        public void ApplyFont() => themeManager.ApplyFont(GetCurrentFont(), FontSettings);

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
