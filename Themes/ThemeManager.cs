using ODEliteTracker.Localisation;
using ODMVVM.ViewModels;
using System.Windows;

namespace ODEliteTracker.Themes
{
    public sealed class ThemeManager : ODObservableObject
    {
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

        /// <summary>Not the user's choice if that can't write their language.</summary>
        public FontChoice FontInUse { get; private set; } = FontChoice.Get(AppFont.Exo2);

        public void ApplyFont(FontChoice font, FontSettings settings)
        {
            FontInUse = FontLetters.FindFor(Loc.Current, font);
            var sizes = settings.GetSizes(FontInUse);

            var resources = Application.Current.Resources;
            resources["AppFont"] = FontInUse.Family;
            resources["AppFontExLarge"] = sizes.ExtraLarge;
            resources["AppFontLarge"] = sizes.Large;
            resources["AppFontRegular"] = sizes.Regular;
            resources["AppFontSmall"] = sizes.Small;
        }
    }
}
