using System.Globalization;
using System.Windows.Data;

namespace ODEliteTracker.WPFConverters
{
    public sealed class DrawerSlideConverter : IMultiValueConverter
    {
        // values[0] = drawer ActualWidth (double)
        // values[1] = IsOpen (bool)
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values.Length >= 2 && values[0] is double width && values[1] is bool isOpen)
            {
                return isOpen ? 0.0 : width;
            }
            return 0.0;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

}