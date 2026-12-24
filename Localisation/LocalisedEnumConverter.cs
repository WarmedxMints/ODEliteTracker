using System.Globalization;
using System.Windows.Data;

namespace ODEliteTracker.Localisation
{
    /// <summary>Shows what an enum value is called in the user's language.</summary>
    public sealed class LocalisedEnumConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is Enum item ? item.GetText() : string.Empty;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
