using System.Windows;
using System.Windows.Media;

namespace ODEliteTracker.Themes
{
    public enum Theme
    {
        OD,
        Dark,
        Light
    }

    public enum AppFont
    {
        EuroStile,
        Exo2,
        Dosis,
        Jura,
        Sintony,
        System,
        EuroCaps
    }

    /// <summary>All the brushes of the app's theme. Use them as dynamic resources, as they are replaced when the theme changes.</summary>
    public sealed class ThemeDictionary : ResourceDictionary
    {
        // The designer has this one too
        public ThemeDictionary() => Apply(ThemePalette.OD);

        public void Apply(ThemePalette palette)
        {
            var brushes = Create(palette);

            // All at once, as every change makes the whole app look its colours up again
            if (MergedDictionaries.Count == 0)
                MergedDictionaries.Add(brushes);
            else
                MergedDictionaries[0] = brushes;
        }

        private static ResourceDictionary Create(ThemePalette palette)
        {
            var ret = new ResourceDictionary();
            void Add(string key, Color colour)
            {
                var brush = new SolidColorBrush(colour);
                brush.Freeze();
                ret.Add(key, brush);
            }

            var text = palette[ThemeColour.Text];
            var disabled = palette[ThemeColour.DisabledText];
            var panels = palette[ThemeColour.Panels];
            var textBoxes = palette[ThemeColour.TextBoxes];
            var bars = palette[ThemeColour.Bars];
            var buttons = palette[ThemeColour.Buttons];
            var buttonText = palette[ThemeColour.ButtonText];
            var highlight = palette[ThemeColour.Highlight];
            var isLight = ColourMaths.IsLight(panels);
            var onHighlight = ColourMaths.GetReadable(highlight);

            // Text
            Add("PrimaryForeground", text);
            Add("PrimaryForegroundDisabled", disabled);
            Add("Header", palette[ThemeColour.Headings]);

            // Backgrounds
            Add("ViewBackground", palette[ThemeColour.Window]);
            Add("IndicatorBackground", ColourMaths.Mix(bars, Colors.Black, 0.06));
            Add("NavigationBarBackground", bars);
            Add("CardBackground", panels);
            Add("CardBackgroundMouseOver", ColourMaths.Mix(panels, Colors.Black, 0.05));
            Add("RowAlternationColour", palette[ThemeColour.AlternateRows]);

            // Text boxes and the like
            var opposite = ColourMaths.GetReadable(textBoxes);
            Add("PrimaryControlBackground", textBoxes);
            Add("PrimaryControlBorder", palette[ThemeColour.Borders]);
            Add("PrimaryControlMouseOver", ColourMaths.Mix(textBoxes, opposite, 0.35));
            Add("PrimaryControlPressed", ColourMaths.WithAlpha(ColourMaths.Mix(textBoxes, opposite, 0.13), 0xBF));

            // Buttons
            Add("EliteBtnBG", buttons);
            Add("EliteBtnFG", buttonText);
            Add("EliteBtnBorder", buttons);
            Add("EliteBtnBGMouseOver", highlight);
            Add("EliteBtnFGMouseOver", onHighlight);
            Add("EliteBtnBGPressed", ColourMaths.GetReadable(onHighlight));
            Add("NavBtnBackground", palette[ThemeColour.NavigationButtons]);
            Add("NavBtnBackgroundDisabled", isLight ? ColourMaths.Mix(disabled, panels, 0.75) : disabled);
            Add("NavBtnForegroundDisabled", isLight ? disabled : ColourMaths.Mix(disabled, Colors.White, 0.32));

            // Scroll bars, and lines between things
            Add("ScrollBarLine", ColourMaths.Mix(highlight, panels, 0.476));
            Add("ScrollBarThumbColour", ColourMaths.Mix(buttons, highlight, 0.416));
            Add("ScrollBarBorder", ColourMaths.WithAlpha(buttons, 0xBF));

            // These mean something, so they only change to be readable
            Add("StatusGood", isLight ? Color.FromRgb(0x1E, 0x7A, 0x2E) : Colors.LimeGreen);
            Add("StatusWarning", isLight ? Color.FromRgb(0x8A, 0x5A, 0x00) : Colors.Gold);
            Add("StatusBad", isLight ? Color.FromRgb(0xC0, 0x1F, 0x1F) : Colors.Red);
            Add("StatusPlanned", isLight ? Color.FromRgb(0x1B, 0x6F, 0xA8) : Color.FromRgb(0x4F, 0xB3, 0xE8));
            Add("StatusNote", isLight ? Color.FromRgb(0x8A, 0x5A, 0x00) : Color.FromRgb(0xE8, 0xB0, 0x40));
            Add("StatusProblem", isLight ? Color.FromRgb(0xC0, 0x1F, 0x1F) : Color.FromRgb(0xFF, 0x50, 0x50));
            Add("StatusAnalysed", isLight ? Color.FromRgb(0x1F, 0x5F, 0x99) : Color.FromRgb(0x5D, 0xA6, 0xE0));
            Add("PersonalColourBrush", isLight ? Color.FromRgb(0xB8, 0x4A, 0x00) : Color.FromRgb(0xFF, 0x6F, 0x00));
            Add("SquadronColourBrush", isLight ? Color.FromRgb(0x0B, 0x6E, 0x6A) : Color.FromRgb(0x98, 0xEA, 0xE7));
            Add("ConflictWinning", isLight ? Color.FromRgb(0xC6, 0xD9, 0xEC) : Color.FromRgb(0x38, 0x48, 0x58));
            Add("ConflictLosing", isLight ? Color.FromRgb(0xF0, 0xD0, 0xD0) : Color.FromRgb(0x4A, 0x2D, 0x2D));
            Add("ConflictDraw", isLight ? Color.FromRgb(0xD8, 0xDB, 0xE0) : Color.FromArgb(0xBF, 0x4D, 0x49, 0x49));
            Add("SelectedBuildBackground", isLight ? ColourMaths.Mix(panels, highlight, 0.25) : Color.FromRgb(0x4A, 0x4A, 0x4A));
            Add("ExoRowBackground", isLight ? palette[ThemeColour.AlternateRows] : Color.FromRgb(0x33, 0x33, 0x33));
            // Behind white pictures that can't be another colour
            Add("LogoBackground", isLight ? Color.FromRgb(0x3B, 0x43, 0x4D) : Colors.Transparent);
            Add("MasscreMissionHighlight", isLight ? Colors.ForestGreen : Color.FromRgb(0xD0, 0xB6, 0x09));
            Add("MasscreMissionStationHighlight", isLight ? Colors.DarkBlue : Colors.Yellow);
            return ret;
        }
    }
}
