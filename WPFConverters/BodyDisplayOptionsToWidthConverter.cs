using ODEliteTracker.Models;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace ODEliteTracker.WPFConverters
{
    public sealed class BodyDisplayOptionsToWidthConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value is not BodyInfoDisplay options)
                return DataGridLength.Auto;
            /*  <sys:Double x:Key="InfoIconWidthDouble">25</sys:Double>
                <sys:Double x:Key="LandmarkIconWidthDouble">50</sys:Double>
                <sys:Double x:Key="GravityWidthDouble">60</sys:Double>*/
            double infoWidth = Application.Current.TryFindResource("InfoIconWidth") as double? ?? 25;
            double landmarkWidth = Application.Current.TryFindResource("LandmarkIconWidth") as double? ?? 50;
            double gravityWidth = Application.Current.TryFindResource("GravityWidth") as double? ?? 60;

            double totalWidth = 0;

            if (options.HasFlag(BodyInfoDisplay.WasDiscovered)) totalWidth += infoWidth;
            if (options.HasFlag(BodyInfoDisplay.Unmapped)) totalWidth += infoWidth;
            if (options.HasFlag(BodyInfoDisplay.Footfall)) totalWidth += infoWidth;
            if (options.HasFlag(BodyInfoDisplay.Terraformable)) totalWidth += infoWidth;
            if (options.HasFlag(BodyInfoDisplay.HasRings)) totalWidth += infoWidth;
            if (options.HasFlag(BodyInfoDisplay.GeoSignals)) totalWidth += landmarkWidth;
            if (options.HasFlag(BodyInfoDisplay.BioSignals)) totalWidth += landmarkWidth;
            if (options.HasFlag(BodyInfoDisplay.MiningLocations)) totalWidth += landmarkWidth;
            if (options.HasFlag(BodyInfoDisplay.SurfaceGravity)) totalWidth += gravityWidth;

            return new DataGridLength(totalWidth);//> 0 ? new DataGridLength(totalWidth + 4) : new DataGridLength(0);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }
}
