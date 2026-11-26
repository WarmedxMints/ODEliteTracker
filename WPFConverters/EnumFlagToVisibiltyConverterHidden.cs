using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ODEliteTracker.WPFConverters
{
    public sealed class EnumFlagToVisibiltyConverterHidden : IValueConverter
    {
        private int targetValue;
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            int mask = (int)parameter;
            targetValue = (int)value;

            var ret = (mask & targetValue) != 0;
            return ret ? Visibility.Visible : Visibility.Hidden;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
