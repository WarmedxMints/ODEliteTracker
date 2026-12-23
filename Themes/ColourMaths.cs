using System.Windows.Media;

namespace ODEliteTracker.Themes
{
    public static class ColourMaths
    {
        /// <param name="amount">0 is all of the first, and 1 all of the second.</param>
        public static Color Mix(Color first, Color second, double amount)
        {
            byte Part(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
            return Color.FromRgb(Part(first.R, second.R), Part(first.G, second.G), Part(first.B, second.B));
        }

        public static Color WithAlpha(Color colour, byte alpha) => Color.FromArgb(alpha, colour.R, colour.G, colour.B);

        /// <summary>How bright it looks, from 0 to 1.</summary>
        public static double GetLuminance(Color colour)
        {
            static double Linear(byte value)
            {
                var part = value / 255d;
                return part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
            }
            return (0.2126 * Linear(colour.R)) + (0.7152 * Linear(colour.G)) + (0.0722 * Linear(colour.B));
        }

        /// <summary>From 1 for the same colour to 21 for black on white, as web pages are checked.</summary>
        public static double GetContrast(Color first, Color second)
        {
            var a = GetLuminance(first) + 0.05;
            var b = GetLuminance(second) + 0.05;
            return a > b ? a / b : b / a;
        }

        /// <summary>Whether dark text is easier to read on it than white.</summary>
        public static bool IsLight(Color colour) => GetContrast(colour, Colors.Black) > GetContrast(colour, Colors.White);

        public static Color GetReadable(Color background) => IsLight(background) ? Colors.Black : Colors.White;

        /// <returns>Hue from 0 to 360, the others from 0 to 1.</returns>
        public static (double Hue, double Saturation, double Value) ToHsv(Color colour)
        {
            double r = colour.R / 255d, g = colour.G / 255d, b = colour.B / 255d;
            var max = Math.Max(r, Math.Max(g, b));
            var range = max - Math.Min(r, Math.Min(g, b));
            var hue = range == 0 ? 0
                : max == r ? 60 * ((g - b) / range)
                : max == g ? 60 * ((b - r) / range + 2)
                : 60 * ((r - g) / range + 4);
            return (hue < 0 ? hue + 360 : hue, max == 0 ? 0 : range / max, max);
        }

        public static Color FromHsv(double hue, double saturation, double value)
        {
            byte Part(double n)
            {
                var k = (n + hue / 60) % 6;
                return (byte)Math.Round(255 * (value - value * saturation * Math.Clamp(Math.Min(k, 4 - k), 0, 1)));
            }
            return Color.FromRgb(Part(5), Part(3), Part(1));
        }
    }
}
