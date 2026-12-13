using System.Globalization;
using System.Windows.Data;

namespace ODEliteTracker.WPFConverters
{
    public class CharCollectionContainsConverter : IValueConverter
    {
        public object Convert(object values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values is ICollection<char> collection && parameter is string s && !string.IsNullOrEmpty(s))
            {
                // XAML passes ConverterParameter as a string, so grab the first char
                char targetChar = s.ToString()[0];
                return collection.Contains(targetChar);
            }
            return false;
        }

        public object ConvertBack(object value, Type targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}