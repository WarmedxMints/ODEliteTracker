using System.Windows;
using System.Windows.Media;

namespace ODEliteTracker.Themes
{
    /// <summary>One of the app's own fonts, or one that is installed on the PC.</summary>
    /// <param name="BuiltIn">Null for an installed one.</param>
    public sealed record FontChoice(string Name, AppFont? BuiltIn)
    {
        public static IReadOnlyList<FontChoice> AllBuiltIn { get; } =
        [
            new("Eurostile", AppFont.EuroStile),
            new("Exo 2", AppFont.Exo2),
            new("Dosis", AppFont.Dosis),
            new("Jura", AppFont.Jura),
            new("Sintony", AppFont.Sintony),
            new("Euro Caps", AppFont.EuroCaps),
            new("System", AppFont.System),
        ];

        public static FontChoice Get(AppFont font) => AllBuiltIn.First(x => x.BuiltIn == font);

        public FontFamily Family { get; } = BuiltIn is { } font ? FontLetters.GetFamily(font) : new(Name);

        // The family is made from the name, so it has no say in whether two are the same
        public bool Equals(FontChoice? other) => other is not null && Name == other.Name && BuiltIn == other.BuiltIn;
        public override int GetHashCode() => HashCode.Combine(Name, BuiltIn);
        public override string ToString() => Name;

        public static bool IsInstalled(string name) => Fonts.SystemFontFamilies.Any(x => x.Source == name);

        /// <summary>Those that can write English, so not the ones made of symbols. Opens every font, so it takes a moment.</summary>
        public static List<FontChoice> FindInstalled() =>
            [.. Fonts.SystemFontFamilies.Where(CanWrite)
                                        .Select(x => x.Source)
                                        .Except(AllBuiltIn.Select(x => x.Name), StringComparer.OrdinalIgnoreCase)
                                        .Order(StringComparer.CurrentCultureIgnoreCase)
                                        .Select(x => new FontChoice(x, null))];

        private static bool CanWrite(FontFamily family)
        {
            try
            {
                var typeface = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                return typeface.TryGetGlyphTypeface(out var glyphs) && !glyphs.Symbol
                    && "AZaz09".All(x => glyphs.CharacterToGlyphMap.ContainsKey(x));
            }
            catch (Exception)
            {
                // A damaged font shouldn't hide the others
                return false;
            }
        }
    }

    public sealed record FontSizes(double Small, double Regular, double Large, double ExtraLarge)
    {
        public const double Minimum = 8;
        public const double Maximum = 40;

        public static FontSizes GetDefault(FontChoice font) => font.BuiltIn switch
        {
            AppFont.Exo2 or AppFont.Jura => new(12, 16, 20, 22),
            AppFont.Dosis => new(14, 16, 18, 20),
            AppFont.EuroStile or AppFont.EuroCaps => new(14, 18, 22, 24),
            _ => new(12, 16, 18, 20),
        };
    }

    public sealed class FontSettings
    {
        /// <summary>The name of the user's font when it isn't one of ours.</summary>
        public string? Installed { get; set; }
        /// <summary>Sizes the user has changed, by the name of the font, as what suits one is wrong for another.</summary>
        public Dictionary<string, FontSizes> Sizes { get; set; } = [];

        public FontSizes GetSizes(FontChoice font) => Sizes.TryGetValue(font.Name, out var sizes) ? sizes : FontSizes.GetDefault(font);
    }
}
