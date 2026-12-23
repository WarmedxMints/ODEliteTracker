using System.Text.RegularExpressions;
using System.Windows.Media;

namespace ODEliteTracker.Themes
{
    /// <summary>The colours that can be picked. Shared themes have them in this order, so new ones go at the end.</summary>
    public enum ThemeColour
    {
        Text,
        Headings,
        DisabledText,
        Window,
        Panels,
        AlternateRows,
        TextBoxes,
        Bars,
        Borders,
        Buttons,
        ButtonText,
        Highlight,
        NavigationButtons,
    }

    /// <summary>Everything a theme is made of. The rest of the app's colours are worked out from these, in <see cref="ThemeDictionary"/>.</summary>
    public sealed partial class ThemePalette
    {
        public static IReadOnlyList<ThemeColour> Colours { get; } = Enum.GetValues<ThemeColour>();

        private readonly Color[] colours;

        private ThemePalette(IEnumerable<Color> colours) => this.colours = [.. colours];

        public Color this[ThemeColour colour] => colours[(int)colour];

        public ThemePalette With(ThemeColour colour, Color value) => new(colours.Select((x, i) => i == (int)colour ? value : x));

        public bool IsSameAs(ThemePalette other) => colours.SequenceEqual(other.colours);

        #region Built in
        public static ThemePalette OD { get; } = Parse("D37D00FFFFFF8080802727272D2D2D383838333333202020D37D006A3004FF6F00FF6F00420A00")!;
        public static ThemePalette Dark { get; } = Parse("CDD3DAFFFFFF5F677116191D1F2329292E352A3037111417515B673039444FC3F74FC3F71B2229")!;
        public static ThemePalette Light { get; } = Parse("2F353D0E1319767D86E4E7EBF5F6F8E9ECF0FFFFFFD5DAE0929CA8D3DDE8174A7C2B6CB0C5D0DC")!;

        public static ThemePalette Get(Theme theme) => theme switch
        {
            Theme.Dark => Dark,
            Theme.Light => Light,
            _ => OD,
        };
        #endregion

        #region As text
        /// <summary>Six digits for each colour.</summary>
        public override string ToString() => string.Concat(colours.Select(x => $"{x.R:X2}{x.G:X2}{x.B:X2}"));

        /// <returns>Null if it isn't a palette.</returns>
        public static ThemePalette? Parse(string? text)
        {
            if (text is null || text.Length < Colours.Count * 6 || !text.All(char.IsAsciiHexDigit))
                return null;
            return new(Colours.Select((_, i) => (Color)ColorConverter.ConvertFromString($"#{text.AsSpan(i * 6, 6)}")));
        }

        private const string CodeStart = "ODTHEME1";

        /// <summary>For giving a theme to someone else.</summary>
        public string GetCode(string name) => $"{CodeStart}:{this}:{name}";

        /// <summary>Finds a code anywhere in some text, so a whole message can be pasted.</summary>
        public static (string Name, ThemePalette Palette)? FindCode(string text)
        {
            var match = CodeRegex().Match(text);
            return match.Success && Parse(match.Groups[1].Value) is { } palette ? (match.Groups[2].Value.Trim(), palette) : null;
        }

        [GeneratedRegex(CodeStart + ":([0-9A-Fa-f]{78}):([^\r\n`]*)")]
        private static partial Regex CodeRegex();
        #endregion
    }
}
