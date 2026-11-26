using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ODEliteTracker.WPFConverters
{
    public class ProgressToPointConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values.Length < 3 ||
                values[0] is not double value ||
                values[1] is not double min ||
                values[2] is not double max)
                return new Point(60, 10);

            const double radius = 60.0;
            const double arcRadius = 50;// radius - (15 / 2);

            double percentage = (max - min) > 0 ? (value - min) / (max - min) : 0;
            percentage = Math.Clamp(percentage, 0, 0.9999);

            double angle = percentage * 2 * Math.PI - (Math.PI / 2);
            double x = radius + arcRadius * Math.Cos(angle);
            double y = radius + arcRadius * Math.Sin(angle);

            return new Point(x, y);
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }
}
