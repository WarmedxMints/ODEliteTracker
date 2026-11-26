using EliteJournalReader;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace ODEliteTracker.WPFConverters
{
    public sealed class StarClassToScoopClassConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value is StarType starType)
            {
                return starType switch
                {
                    StarType.K or StarType.G or StarType.B or StarType.F or StarType.O or StarType.A or StarType.M => Application.Current.TryFindResource("ScoopableStar") as SolidColorBrush,
                    StarType.N => Application.Current.TryFindResource("NeutronStar") as SolidColorBrush,
                    _ => Application.Current.TryFindResource("NonScoopableStar") as SolidColorBrush,
                };
            }
            return new SolidColorBrush(Colors.Black);
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            return null;
        }
    }
}
