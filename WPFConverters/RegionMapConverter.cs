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
                    return GetTintedBrush("PrimaryForeground", 0.7);
                }
                var region = (GalacticRegions)int.Parse(index);

                if (regions.Contains(GalacticRegions.Unknown) || regions.Contains(region))
                {
                    return GetTintedBrush("PrimaryForeground", 1);
                }
                return GetTintedBrush("PrimaryForeground", 0.5);
            }
            return GetTintedBrush("PrimaryForeground", 0.5);
        }

        public object? ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return new NotImplementedException();
        }

        private static SolidColorBrush GetTintedBrush(string resourceKey, double opacity)
        {
            if (Application.Current.TryFindResource(resourceKey) is SolidColorBrush baseBrush)
            {
                var clone = baseBrush.Clone();
                clone.Opacity = opacity;
                if (clone.CanFreeze)
                    clone.Freeze();
                return clone;
            }

            return Brushes.Transparent;
        }
    }
}