using ODMVVM.ViewModels;
using System.Windows;
using System.Windows.Media;

namespace ODEliteTracker.Themes
{
    public sealed class ThemeManager : ODObservableObject
    {
        private readonly Uri FontBaseUri = new("pack://application:,,,/Assets/Fonts/");

        /// <summary>What the app is using now.</summary>
        public ThemePalette Palette { get; private set; } = ThemePalette.OD;

        /// <summary>The colours have changed.</summary>
        public event EventHandler? PaletteChanged;
        /// <summary>The user has added, renamed, removed or picked a theme.</summary>
        public event EventHandler? ThemesChanged;

        public void SetPalette(ThemePalette palette)
        {
            if (Application.Current.Resources.MergedDictionaries.OfType<ThemeDictionary>().FirstOrDefault() is not { } dictionary)
                return;

            Palette = palette;
            dictionary.Apply(palette);
            PaletteChanged?.Invoke(this, EventArgs.Empty);
        }

        public void OnThemesChanged() => ThemesChanged?.Invoke(this, EventArgs.Empty);

        public void ApplyFont(AppFont font)
        {
            var resources = Application.Current.Resources;

            switch (font)
            {
                case AppFont.Exo2:
                    resources["AppFont"] = new FontFamily(FontBaseUri, "./#Exo 2");
                    resources["AppFontExLarge"] = 22d;
                    resources["AppFontLarge"] = 20d;
                    resources["AppFontRegular"] = 16d;
                    resources["AppFontSmall"] = 12d;
                    break;
                case AppFont.Dosis:
                    resources["AppFont"] = new FontFamily(FontBaseUri, "./#Dosis");
                    resources["AppFontExLarge"] = 20d;
                    resources["AppFontLarge"] = 18d;
                    resources["AppFontRegular"] = 16d;
                    resources["AppFontSmall"] = 14d;
                    break;
                case AppFont.Jura:
                    resources["AppFont"] = new FontFamily(FontBaseUri, "./#Jura");
                    resources["AppFontExLarge"] = 22d;
                    resources["AppFontLarge"] = 20d;
                    resources["AppFontRegular"] = 16d;
                    resources["AppFontSmall"] = 12d;
                    break;
                case AppFont.EuroStile:
                    resources["AppFont"] = new FontFamily(FontBaseUri, "./#Eurostile");
                    resources["AppFontExLarge"] = 24d;
                    resources["AppFontLarge"] = 22d;
                    resources["AppFontRegular"] = 18d;
                    resources["AppFontSmall"] = 14d;
                    break;
                case AppFont.System:
                    // The one Windows uses for its own windows, which is what a browser calls system-ui
                    resources["AppFont"] = SystemFonts.MessageFontFamily;
                    resources["AppFontExLarge"] = 20d;
                    resources["AppFontLarge"] = 18d;
                    resources["AppFontRegular"] = 16d;
                    resources["AppFontSmall"] = 12d;
                    break;
                default:
                case AppFont.Sintony:
                    resources["AppFont"] = new FontFamily(FontBaseUri, "./#Sintony");
                    resources["AppFontExLarge"] = 20d;
                    resources["AppFontLarge"] = 18d;
                    resources["AppFontRegular"] = 16d;
                    resources["AppFontSmall"] = 12d;
                    break;
            }
        }
    }
}