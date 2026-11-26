using System.Globalization;
using System.Windows.Data;

namespace ODEliteTracker.WPFConverters
{
    public class IsCompleteConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values.Length < 2 ||
                values[0] is not double value ||
                values[1] is not double max)
                return false;

            return value >= max;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }
}
