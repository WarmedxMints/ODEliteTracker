using ODEliteTracker.Localisation;

namespace ODEliteTracker.Models.CommanderLogs
{
    /// <summary>
    /// The journal only says that a Thargoid was destroyed, so what it was has to come from the bond.
    /// Checked against journals from April 2022 to August 2026 and Frontier's notes for updates 14.02 and 18.06.
    /// </summary>
    public static class ThargoidBonds
    {
        public const string Faction = "$faction_Thargoid;";

        // Update 14.02 lowered the bonds, and 18.06 raised them again except for the Orthrus
        private static readonly DateTime lowered = new(2023, 1, 31, 0, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime raised = new(2024, 5, 28, 0, 0, 0, DateTimeKind.Utc);

        /// <returns>Null if nothing is known to have paid this.</returns>
        public static string? GetVariant(long reward, DateTime time) => reward switch
        {
            // The names are the same in every language of the app, like the ships
            25_000 => "Revenant",
            10_000 or 65_000 or 75_000 or 80_000 => "Scout",
            1_000_000 => "Banshee",
            // The Glaive and Scythe pay the same
            4_500_000 => Loc.Later("Hunter (Glaive or Scythe)"),
            2_000_000 or 6_500_000 or 8_000_000 => "Cyclops",
            6_000_000 or 20_000_000 or 24_000_000 => "Basilisk",
            10_000_000 or 34_000_000 => "Medusa",
            40_000_000 => time >= lowered && time < raised ? "Orthrus" : "Medusa",
            25_000_000 or 30_000_000 => "Orthrus",
            15_000_000 => time < raised ? "Hydra" : "Orthrus",
            50_000_000 or 60_000_000 => "Hydra",
            _ => null
        };
    }
}
