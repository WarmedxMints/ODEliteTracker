using ODEliteTracker.Localisation;
using ODMVVM.Helpers.Mining;

namespace ODEliteTracker.ViewModels.ModelViews.Mining
{
    /// <summary>What the game and server's words are on screen.</summary>
    internal static class MiningText
    {
        public static IReadOnlyList<string> Powers { get; } =
        [
            "A. Lavigny-Duval", "Aisling Duval", "Archon Delaine", "Denton Patreus", "Edmund Mahon", "Felicia Winters",
            "Jerome Archer", "Li Yong-Rui", "Nakato Kaine", "Pranav Antal", "Yuri Grom", "Zemina Torval"
        ];

        public static string GetName(RingKind ring) => ring switch
        {
            RingKind.Rocky => Loc.Get("Rocky"),
            RingKind.MetalRich => Loc.Get("Metal Rich"),
            RingKind.Metallic => Loc.Get("Metallic"),
            _ => Loc.Get("Icy")
        };

        public static string GetNames(IEnumerable<RingKind> rings) => string.Join(", ", rings.Select(GetName));

        /// <summary>One nobody has scanned can be either of two.</summary>
        public static string GetTypeName(string? type) => type switch
        {
            "Rocky" => GetName(RingKind.Rocky),
            "Metal Rich" => GetName(RingKind.MetalRich),
            "Metallic" => GetName(RingKind.Metallic),
            "Icy" => GetName(RingKind.Icy),
            "Metallic or Metal Rich" => Loc.Get("Metallic or Metal Rich"),
            "Icy or Rocky" => Loc.Get("Icy or Rocky"),
            _ => Loc.Get("Unknown")
        };

        public static string GetReserveName(string? reserve) => reserve switch
        {
            "Pristine" => Loc.Get("Pristine"),
            "Major" => Loc.Get("Major"),
            "Common" => Loc.Get("Common"),
            "Low" => Loc.Get("Low"),
            "Depleted" => Loc.Get("Depleted"),
            _ => Loc.Get("Unknown")
        };

        public static string GetSiteName(string site) => site switch
        {
            "Low" => Loc.Get("Low"),
            "Medium" => Loc.Get("Medium"),
            "High" => Loc.Get("High"),
            _ => Loc.Get("Hazardous")
        };

        public static string GetPowerState(string? state) => state switch
        {
            "Exploited" => Loc.Get("Exploited"),
            "Fortified" => Loc.Get("Fortified"),
            "Stronghold" => Loc.Get("Stronghold"),
            "Unoccupied" => Loc.Get("Unoccupied"),
            _ => string.Empty
        };

        public static string GetAge(DateTime time)
        {
            var age = DateTime.UtcNow - time.ToUniversalTime();
            return age.TotalHours < 1 ? Loc.Get("seen in the last hour")
                : age.TotalDays < 1 ? Loc.Format($"seen {(int)age.TotalHours} h ago")
                : Loc.Format($"seen {(int)age.TotalDays} d ago");
        }
    }
}
