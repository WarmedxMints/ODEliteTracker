using Newtonsoft.Json.Linq;
using ODEliteTracker.Extensions;

namespace ODEliteTracker.Services
{
    /// <summary>Rules for what can be sent to EDSM and Inara.</summary>
    internal static class JournalUploadRules
    {
        /// <summary>They only accept data from the live game, not Legacy or beta versions.</summary>
        public static bool IsLiveGameVersion(string? gameVersion)
            => string.IsNullOrEmpty(gameVersion)
            || (!gameVersion.StartsWith('3')
                && !gameVersion.Contains("beta", StringComparison.OrdinalIgnoreCase)
                && !gameVersion.Contains("alpha", StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Whether the commander is aboard another commander's ship after this event, remotely or in person.
        /// The journal then has the captain's movements, which would be recorded as this commander's in their own ship.
        /// </summary>
        public static bool IsOnCrew(JObject raw, bool isOnCrew, string? commanderName) => raw.Value<string>("event") switch
        {
            "JoinACrew" => IsOtherCaptain(raw, commanderName),
            "Embark" => raw["Multicrew"].GetBool() ?? false,
            // Covers waking up in our own ship after the captain's was destroyed, or loading in aboard theirs
            "Location" => raw["Multicrew"].GetBool() ?? isOnCrew,
            "QuitACrew" or "Disembark" or "LoadGame" => false,
            _ => isOnCrew
        };

        /// <summary>Whether a JoinACrew event is for another commander's ship, and not our own.</summary>
        public static bool IsOtherCaptain(JObject raw, string? commanderName)
            => string.IsNullOrEmpty(commanderName)
            || !string.Equals(raw.Value<string>("Captain"), commanderName, StringComparison.OrdinalIgnoreCase);
    }
}
