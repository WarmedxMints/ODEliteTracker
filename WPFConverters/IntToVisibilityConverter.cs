using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ODEliteTracker.WPFConverters
{
    public sealed class IntToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (parameter == null || value is null)
                return Visibility.Collapsed;

            if (parameter is string s)
            {
                Enum.TryParse(typeof(Visibility), s, out var visibility);

                if (value is int idx)
                {
                    return idx > 0 ? Visibility.Visible : visibility ?? Visibility.Collapsed;
                }

                if (value?.GetType().IsEnum ?? false)
                {
                    int enumVal = (int)value;
                    return enumVal > 0 ? Visibility.Visible : visibility ?? Visibility.Collapsed;
                }
                if (value is double d)
                {
                    return Math.Abs(d) > 0.99d ? Visibility.Visible : visibility ?? Visibility.Collapsed;
                }
                return Visibility.Visible;
            }

            if (parameter is Visibility vis && value is int i)
            {
                return i > 0 ? Visibility.Visible : vis;
            }
            return Visibility.Visible;
        }

        public object? ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
