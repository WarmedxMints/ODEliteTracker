using EliteJournalReader;

namespace ODEliteTracker.Models.Settings
{
    /// <summary>The user's own server to send journal events to. Nothing is sent until they choose a commander and the events.</summary>
    public sealed class EventServerSettings
    {
        public string Address { get; set; } = string.Empty;

        /// <summary>Sent with each message so the server knows who it is from.</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>The names of the commanders to send for. Not their ids, as those change if the database is reset.</summary>
        public HashSet<string> Commanders { get; set; } = [];

        public HashSet<JournalTypeEnum> Events { get; set; } = [];
    }
}
