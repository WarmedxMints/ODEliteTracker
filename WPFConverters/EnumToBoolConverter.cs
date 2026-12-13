using System.Globalization;
using System.Windows.Data;

namespace ODEliteTracker.WPFConverters
{
    public sealed class EnumToBoolConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value != null && parameter != null && value.Equals(parameter);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => value is true && parameter != null ? parameter : Binding.DoNothing;
    }
}