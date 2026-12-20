namespace ODEliteTracker.Models.Engineering
{
    /// <summary>The pips that each part of the power distributor has, from 0 to 4.</summary>
    public sealed record ShipPips(double Systems, double Engines, double Weapons)
    {
        /// <summary>The most that one of them can have.</summary>
        public const int Most = 4;

        /// <summary>How outfitting works out its figures.</summary>
        public static ShipPips Full { get; } = new(Most, Most, Most);

        /// <summary>Percent of the damage to the shields that pips to systems stop, on top of the resistances.</summary>
        public double ShieldReduction => 60 * Math.Pow(Systems / Most, 0.85);

        /// <summary>How much of its full rate a capacitor recharges at.</summary>
        public static double GetRecharge(double pips) => Math.Pow(pips / Most, 1.1);
    }
}
