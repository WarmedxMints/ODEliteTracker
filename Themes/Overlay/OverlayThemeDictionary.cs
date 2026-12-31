using System.Windows;
using System.Windows.Media;

namespace ODEliteTracker.Themes.Overlay
{
    public enum OverlayTheme
    {
        ODBright,
        OD,
        Dark,
        Light,
        /// <summary>The same colours as the rest of the app.</summary>
        MatchApp,
    }

    public sealed class OverlayThemeDictionary : ResourceDictionary
    {
        // The designer has this one too
        public OverlayThemeDictionary() => Apply(OverlayTheme.ODBright, ThemePalette.OD);

        /// <param name="app">What the app is using.</param>
        public void Apply(OverlayTheme theme, ThemePalette app)
        {
            var brushes = theme switch
            {
                OverlayTheme.MatchApp => Create(app[ThemeColour.Panels], app[ThemeColour.Borders], app[ThemeColour.Bars], app[ThemeColour.Text], app[ThemeColour.Headings]),
                OverlayTheme.Light => Create(Color.FromRgb(0xF4, 0xF4, 0xF4), Colors.Black, Color.FromRgb(0xC7, 0xC7, 0xC7), Colors.Black, Colors.Black),
                OverlayTheme.Dark => Create(DarkCard, Colors.DarkGray, DarkTitleBar, Color.FromRgb(0xF3, 0xF3, 0xF3), Colors.White),
                OverlayTheme.OD => Create(DarkCard, Orange, DarkTitleBar, Orange, Colors.White),
                _ => Create(DarkCard, Orange, DarkTitleBar, Colors.Yellow, Colors.White),
            };

            // All at once, as every change makes the whole app look its colours up again
            if (MergedDictionaries.Count == 0)
                MergedDictionaries.Add(brushes);
            else
                MergedDictionaries[0] = brushes;
        }

        private static readonly Color Orange = Color.FromRgb(0xD3, 0x7D, 0x00);
        private static readonly Color DarkCard = Color.FromRgb(0x2D, 0x2D, 0x2D);
        private static readonly Color DarkTitleBar = Color.FromRgb(0x20, 0x20, 0x20);

        private static ResourceDictionary Create(Color card, Color border, Color titleBar, Color foreground, Color header)
        {
            static SolidColorBrush Brush(Color colour)
            {
                var brush = new SolidColorBrush(colour);
                brush.Freeze();
                return brush;
            }

            var isLight = 0.299 * card.R + 0.587 * card.G + 0.114 * card.B > 128;

            return new()
            {
                // The pop-outs make their own brushes from this one, to fade them
                { "Overlay_CardBackGrounColour", card },
                { "Overlay_CardBackground", Brush(card) },
                { "Overlay_BorderBrush", Brush(border) },
                { "Overlay_TitleBarBrush", Brush(titleBar) },
                { "Overlay_ForegroundBrush", Brush(foreground) },
                { "Overlay_HeaderBrush", Brush(header) },
                // The lights either side of a station's entrance
                { "Overlay_GreenLightBrush", Brush(isLight ? Color.FromRgb(0x1B, 0x7F, 0x2A) : Color.FromRgb(0x3F, 0xC4, 0x50)) },
                { "Overlay_RedLightBrush", Brush(isLight ? Color.FromRgb(0xB7, 0x1C, 0x1C) : Color.FromRgb(0xF0, 0x4A, 0x3C)) },
            };
        }
    }
}
