using System.Globalization;
using System.Windows.Data;

namespace ODEliteTracker.WPFConverters
{
    public sealed class PercentageConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is double total && total > 0 &&
                double.TryParse(parameter?.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out double pct))
            {
                return total * pct;
            }
            return 0.0;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }

}