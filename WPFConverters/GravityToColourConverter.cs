using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace ODEliteTracker.WPFConverters
{
    public sealed class GravityToColourConverter : IValueConverter
    {
        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            double i = (double)value;

            SolidColorBrush? colour;

            if (i < 0.001)
            {
                colour = new()
                {
                    Color = Colors.Transparent
                };
                return colour;
            }
            if (i <= 0.8)
            {
                colour = Application.Current.TryFindResource("LowGravity") as SolidColorBrush;
                return colour;
            }
            if (i <= 1.2)
            {
                colour = Application.Current.TryFindResource("MedGravity") as SolidColorBrush;
                return colour;
            }

            colour = Application.Current.TryFindResource("HighGravity") as SolidColorBrush;
            return colour;
        }

        public object? ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return string.Empty;
        }
    }
}
