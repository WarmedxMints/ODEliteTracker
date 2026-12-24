using ODEliteTracker.Localisation;
using ODMVVM.Helpers;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ODEliteTracker.Models.CommanderLogs
{
    /// <summary>Readable names for what the journal writes in its own way.</summary>
    public static partial class LogNames
    {
        private const string PlayerPrefix = "$cmdr_decorate:#name=";

        // The localised name is often missing for these
        private static readonly (string Id, string Name)[] targets =
        [
            ("lightassaultsuitai", "Scout"),
            ("assaultsuitai", "Commando"),
            ("closesuitai", "Striker"),
            ("rangedsuitai", "Sharpshooter"),
            ("heavysuitai", "Enforcer"),
            ("citizensuitai", "Citizen"),
            ("bombskimmer", "Stinger"),
            ("skimmer", "Skimmer"),
            ("unknownsaucer", "Thargoid Interceptor"),
            ("scout_", "Thargoid Scout"),
            ("thargon", "Thargon Swarm"),
            ("glaive", "Thargoid Hunter"),
            ("scythe", "Thargoid Hunter"),
            ("tg_banshee", "Thargoid Banshee"),
            ("tg_skimmer", "Thargoid Revenant"),
            ("titan_", "Thargoid Titan"),
            ("ps_turret", "Turret"),
        ];

        // The first that fits is used
        private static readonly (string Id, string Name)[] missionTypes =
        [
            ("Passenger", Loc.Later("Passengers")),
            ("Sightseeing", Loc.Later("Passengers")),
            ("LongDistance", Loc.Later("Passengers")),
            ("Altruism", Loc.Later("Donation")),
            ("Assassinat", Loc.Later("Assassination")),
            ("Massacre", Loc.Later("Massacre")),
            ("Onslaught", Loc.Later("Massacre")),
            ("Courier", Loc.Later("Courier")),
            ("Salvage", Loc.Later("Salvage")),
            ("Rescue", Loc.Later("Rescue")),
            ("Heist", Loc.Later("Heist")),
            ("Sabotage", Loc.Later("Sabotage")),
            ("Disable", Loc.Later("Sabotage")),
            ("Hack", Loc.Later("Hacking")),
            ("Smuggle", Loc.Later("Smuggling")),
            ("Defence", Loc.Later("Defence")),
            ("Reboot", Loc.Later("Settlement Reboot")),
            ("Scan", Loc.Later("Scanning")),
            ("Collect", Loc.Later("Source and Return")),
            ("Delivery", Loc.Later("Delivery")),
            ("Mining", Loc.Later("Mining")),
        ];

        public static bool IsPlayer(string? pilot) => pilot?.StartsWith(PlayerPrefix, StringComparison.OrdinalIgnoreCase) == true;

        public static bool IsOnFoot(string target)
            => target.Contains("suitai", StringComparison.OrdinalIgnoreCase) || target.Contains("skimmer", StringComparison.OrdinalIgnoreCase);

        /// <summary>The name of a pilot, without the markup the game puts around some of them.</summary>
        public static string GetPilot(string? name, string? localised)
        {
            var text = string.IsNullOrWhiteSpace(localised) || localised.StartsWith('$') ? name : localised;
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            var match = DecoratedName().Match(text);
            return (match.Success ? match.Groups[1].Value : text).Trim();
        }

        /// <summary>A ship, or whatever else was destroyed or did the destroying.</summary>
        public static string GetTarget(string? id, string? localised)
        {
            if (string.IsNullOrWhiteSpace(id))
                return string.Empty;

            var ship = EliteHelpers.ConvertShipName(id);
            if (ship != id)
                return ship;

            foreach (var target in targets)
            {
                if (id.StartsWith(target.Id, StringComparison.OrdinalIgnoreCase))
                    return target.Name;
            }

            if (id.Equals("scout", StringComparison.OrdinalIgnoreCase))
                return "Thargoid Scout";
            return string.IsNullOrWhiteSpace(localised) || localised.StartsWith('$') ? SplitWords(id) : localised;
        }

        public static string GetStation(string? name, string? localised)
        {
            var text = string.IsNullOrWhiteSpace(localised) ? name : localised;
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            text = text.Replace("$EXT_PANEL_ColonisationShip;", "Colonisation Ship -");
            var market = StationId().Match(text);
            return market.Success ? SplitWords(market.Groups[1].Value) : text.Trim();
        }

        /// <summary>Old events have no mission title, only an ID.</summary>
        public static string GetMission(string? id, string? localised)
        {
            if (!string.IsNullOrWhiteSpace(localised) && !localised.StartsWith('$'))
                return localised.Trim();

            var name = MissionId().Replace(id ?? string.Empty, string.Empty);
            return name.Length == 0 ? Loc.Get("Unknown") : SplitWords(name);
        }

        /// <summary>The kind of mission, which is somewhere in its ID.</summary>
        public static string GetMissionType(string id)
        {
            foreach (var type in missionTypes)
            {
                if (id.Contains(type.Id, StringComparison.OrdinalIgnoreCase))
                    return Loc.Get(type.Name);
            }
            return Loc.Get("Other");
        }

        public static string GetCommodity(string? id, string? localised)
        {
            if (!string.IsNullOrWhiteSpace(localised) && !localised.StartsWith('$'))
                return localised;
            return SplitWords(CommodityId().Replace(id ?? string.Empty, "$1"));
        }

        public static string SplitWords(string text)
        {
            var words = WordBreak().Replace(text.Trim('$', ';').Replace('_', ' '), " ").Trim();
            return words == words.ToLowerInvariant() ? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(words) : words;
        }

        [GeneratedRegex("#name=([^;]*)", RegexOptions.IgnoreCase)]
        private static partial Regex DecoratedName();

        [GeneratedRegex(@"^\$([^:;]+)[:;]")]
        private static partial Regex StationId();

        [GeneratedRegex("^Mission_|_name$", RegexOptions.IgnoreCase)]
        private static partial Regex MissionId();

        [GeneratedRegex(@"^\$(.*)_name;$", RegexOptions.IgnoreCase)]
        private static partial Regex CommodityId();

        [GeneratedRegex("(?<=[a-z])(?=[A-Z])| {2,}")]
        private static partial Regex WordBreak();
    }
}
