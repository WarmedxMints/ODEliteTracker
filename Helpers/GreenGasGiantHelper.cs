using EliteJournalReader;

namespace ODEliteTracker.Helpers
{
    /// <summary>
    /// Predicts "Green Gas Giants" using the community cloud-layer model published by the edGGG project
    /// (https://ed-ggg.github.io/edggg/densitydemo.html).
    ///
    /// Summary of the model:
    ///  - A gas giant has 7 cloud layers. The bottom layer is the surface temperature (T).
    ///  - The layer temperatures form a ladder: T + k * step, k = 0..6,
    ///    where step = (top - T) / 7 and top = min(T + reach, ceiling(T)).
    ///  - reach = (6500 / 9) * (T / 1300)^1.2 * density^0.2 (density in kg/m^3).
    ///  - Each layer is coloured from a chart of temperature bands. A layer that lands exactly on a band
    ///    boundary (a "crack") gets no colour and is left at the default green.
    ///
    /// Some planets get a random nudge to their ladder before it is built (e.g. every class II below 280 K),
    /// which can't be predicted from the journal, so this only catches the deterministic cases.
    /// </summary>
    public static class GreenGasGiantHelper
    {
        private const double EarthMassKg = 5.97219e24;
        private const int LayerCount = 7;
        // edGGG publishes this as 722.2. Fitting the edastro GGG catalogue gives 722.222 (6500/9),
        // and the rounded value leaves density-dependent rungs ~0.004 K short of the crack
        private const double ReachCoefficient = 6500d / 9d;
        private const double ClassIIIMinStep = 30d;
        // Journal values carry ~7 significant digits, so a rung "equals" a crack within that precision.
        // All 45 predictable GGGs in the edastro catalogue (checked against Spansh data) land within 8.2e-8,
        // while the nearest non-green rung was 0.14 K away, so 2e-7 gives headroom without false positives
        private const double RelativeTolerance = 2e-7;

        private static readonly double[] ClassIAmmoniaCracks = [115, 250, 270, 370, 700, 900, 1400];
        private static readonly double[] StandardCracks = [114, 210, 270, 370, 700, 900, 1400];

        public readonly record struct GreenGasGiantMatch(int Layer, double LayerTemperature, double Crack);

        public static bool IsGasGiant(PlanetClass planetClass) => GetCracks(planetClass) != null;

        /// <summary>
        /// Checks whether a gas/water giant has a cloud layer landing on a colour band boundary.
        /// </summary>
        /// <param name="planetClass">Body planet class</param>
        /// <param name="surfaceTemp">Surface temperature in kelvin</param>
        /// <param name="massEM">Mass in Earth masses</param>
        /// <param name="radiusKm">Radius in kilometres</param>
        public static GreenGasGiantMatch? Predict(PlanetClass planetClass, double surfaceTemp, double massEM, double radiusKm)
        {
            var cracks = GetCracks(planetClass);

            if (cracks == null || surfaceTemp <= 0 || massEM <= 0 || radiusKm <= 0)
                return null;

            var radiusM = radiusKm * 1000d;
            var density = massEM * EarthMassKg / (4d / 3d * Math.PI * Math.Pow(radiusM, 3));
            var reach = ReachCoefficient * Math.Pow(surfaceTemp / 1300d, 1.2) * Math.Pow(density, 0.2);
            var top = Math.Min(surfaceTemp + reach, GetCeiling(surfaceTemp));
            var step = (top - surfaceTemp) / LayerCount;

            if (planetClass == PlanetClass.SudarskyClassIIIGasGiant)
                step = Math.Max(step, ClassIIIMinStep);

            for (int k = 0; k < LayerCount; k++)
            {
                var rung = surfaceTemp + k * step;

                foreach (var crack in cracks)
                {
                    if (Math.Abs(rung - crack) <= crack * RelativeTolerance)
                        return new GreenGasGiantMatch(k + 1, rung, crack);
                }
            }

            return null;
        }

        private static double GetCeiling(double surfaceTemp)
        {
            return surfaceTemp switch
            {
                < 75 => 100,
                < 330 => 340,
                < 680 => 700,
                < 900 => 1200,
                < 1400 => 1500,
                _ => 5000
            };
        }

        private static double[]? GetCracks(PlanetClass planetClass)
        {
            return planetClass switch
            {
                PlanetClass.SudarskyClassIGasGiant or PlanetClass.GasGiantWithAmmoniaBasedLife => ClassIAmmoniaCracks,
                PlanetClass.SudarskyClassIIGasGiant
                or PlanetClass.SudarskyClassIIIGasGiant
                or PlanetClass.SudarskyClassIVGasGiant
                or PlanetClass.SudarskyClassVGasGiant
                or PlanetClass.GasGiantWithWaterBasedLife
                or PlanetClass.HeliumGasGiant
                or PlanetClass.HeliumRichGasGiant
                or PlanetClass.WaterGiant
                or PlanetClass.WaterGiantWithLife => StandardCracks,
                _ => null
            };
        }
    }
}
