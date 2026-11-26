using EliteJournalReader;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace ODEliteTracker.WPFConverters
{
    public sealed class RegionMapConverter : IValueConverter
    {
        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is List<GalacticRegions> regions && parameter is string index)
            {
                if (regions is null || regions.Count == 0)
                {
                    return Application.Current.TryFindResource("PrimaryForeground") as SolidColorBrush;
                }
                var region = (GalacticRegions)int.Parse(index);

                if (regions.Contains(GalacticRegions.Unknown) || regions.Contains(region))
                {
                    return Application.Current.TryFindResource("PrimaryForeground") as SolidColorBrush;
                }
                return Application.Current.TryFindResource("ScrollBarLine") as SolidColorBrush;
            }
            return Application.Current.TryFindResource("ScrollBarLine") as SolidColorBrush;
        }

        public object? ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return new NotImplementedException();
        }
    }
}
