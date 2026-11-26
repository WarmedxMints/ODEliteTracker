namespace ODEliteTracker.Helpers
{
    public static class SystemBodyHelpers
    {
        public static double DistanceBetweenLongLats(double latitude, double longitude, double targetLat, double targetLong, double radius)
        {
            /* https://www.movable-type.co.uk/scripts/latlong.html
             * const R = 6371e3; // metres
             * const φ1 = lat1 * Math.PI/180; // φ, λ in radians
             * const φ2 = lat2 * Math.PI/180;
             * const Δφ = (lat2-lat1) * Math.PI/180;
             * const Δλ = (lon2-lon1) * Math.PI/180;
             * const a = Math.sin(Δφ/2) * Math.sin(Δφ/2) +
             * Math.cos(φ1) * Math.cos(φ2) *
             * Math.sin(Δλ/2) * Math.sin(Δλ/2);
             * const c = 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1-a));
             * const d = R * c; // in metres
             */

            double lat1 = Radians(latitude);
            double lat2 = Radians(targetLat);
            double deltaLong = Radians(targetLong - longitude);
            double deltaLat = Radians(targetLat - latitude);

            double a = (Math.Sin(deltaLat / 2) * Math.Sin(deltaLat / 2)) + Math.Cos(lat1) * Math.Cos(lat2) * (Math.Sin(deltaLong / 2) * Math.Sin(deltaLong / 2));
            double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));

            return radius * c;
        }

        private static double Radians(double value)
        {
            return value * (Math.PI / 180.0);
        }

        public static double OrbitalDistance(double orbitalPeriodSeconds)
        {
            var timeInYears = orbitalPeriodSeconds / 31_556_952;

            var distanceInAU = Math.Pow(Math.Pow(timeInYears, 2), 1d / 3d);

            var distanceInLs = distanceInAU * 499.00478380614;

            return distanceInLs;
        }

        public static string FormatMeters(double num)
        {
            num = MaxThreeSignificantDigits(num);
            if (Math.Abs(num) >= 1000000000)
            {
                return $"{num / 1000000D:N0} Mm";
            }
            if (Math.Abs(num) >= 1000000)
            {
                return $"{num / 1000000D:N1} Mm";
            }
            if (Math.Abs(num) >= 1000)
            {
                return $"{num / 1000D:N1} km";
            }

            return $"{num:N1} m";
        }

        private static double MaxThreeSignificantDigits(double x)
        {
            if (x == 0)
                return 0;

            double scale = Math.Pow(10, Math.Floor(Math.Log10(Math.Abs(x))) + 1);
            return scale * Math.Round(x / scale, 3);
        }
    }
}
