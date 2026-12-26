using ODEliteTracker.Localisation;
using System.Windows;
using System.Windows.Media;

namespace ODEliteTracker.Themes
{
    /// <summary>Finds which of the app's fonts can write a language.</summary>
    public static class FontLetters
    {
        private static readonly Uri baseUri = new("pack://application:,,,/Assets/Fonts/");
        // Exo 2 has the most letters of those that look the part, then Jura adds Greek. Windows has the rest
        private static readonly AppFont[] substitutes = [AppFont.Exo2, AppFont.Jura];

        public static FontFamily GetFamily(AppFont font) => font switch
        {
            AppFont.Exo2 => new(baseUri, "./#Exo 2"),
            AppFont.Dosis => new(baseUri, "./#Dosis"),
            AppFont.Jura => new(baseUri, "./#Jura"),
            AppFont.EuroStile => new(baseUri, "./#Eurostile"),
            AppFont.EuroCaps => new(baseUri, "./#Euro Caps"),
            // The one Windows uses for its own windows, which is what a browser calls system-ui
            AppFont.System => SystemFonts.MessageFontFamily,
            _ => new(baseUri, "./#Sintony"),
        };

        /// <summary>
        /// The user's font, or the closest that has every letter of the language.
        /// Otherwise the missing letters would come from another font, in the middle of a word.
        /// </summary>
        public static FontChoice FindFor(Language language, FontChoice wanted)
        {
            if (HasLetters(wanted, language))
                return wanted;

            foreach (var font in substitutes.Select(FontChoice.Get))
            {
                if (HasLetters(font, language))
                    return font;
            }
            return FontChoice.Get(AppFont.System);
        }

        private static bool HasLetters(FontChoice font, Language language)
        {
            // Windows finds another font itself for any it doesn't have
            if (font.BuiltIn == AppFont.System || language == Language.English)
                return true;

            var typeface = new Typeface(font.Family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            return !typeface.TryGetGlyphTypeface(out var glyphs) || language.Letters.All(x => glyphs.CharacterToGlyphMap.ContainsKey(x));
        }
    }
}
