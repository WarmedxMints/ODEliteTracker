using System.Globalization;
using System.Windows.Data;

namespace ODEliteTracker.WPFConverters
{
    public class ProgressToLargeArcConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values.Length < 3 ||
                values[0] is not double value ||
                values[1] is not double min ||
                values[2] is not double max)
                return false;

            double percentage = (max - min) > 0 ? (value - min) / (max - min) : 0;
            return percentage > 0.5;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }
}
