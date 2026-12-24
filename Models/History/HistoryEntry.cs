using EliteJournalReader;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Localisation;
using ODJournalDatabase.Database.DTOs;
using ODJournalDatabase.JournalManagement;

namespace ODEliteTracker.Models.History
{
    /// <summary>A journal event as shown in the history view.</summary>
    public sealed class HistoryEntry
    {
        private HistoryEntry(string filename, long offset, DateTime timeStamp, JournalTypeEnum eventType, string json, JournalEventArgs? args, JObject? source)
        {
            Key = (filename, offset);
            TimeStamp = timeStamp;
            EventType = eventType;
            Json = json;
            EventName = HistoryEvents.GetName(eventType);

            try
            {
                Information = args?.GetSummary() ?? string.Empty;
            }
            catch (Exception)
            {
                // Still worth a row without it, the json can be copied
                Information = string.Empty;
            }

            SystemName = GetText(source, "StarSystem") ?? GetText(source, "SystemName") ?? GetText(source, "System");
        }

        public (string Filename, long Offset) Key { get; }
        public DateTime TimeStamp { get; }
        public JournalTypeEnum EventType { get; }
        public string EventName { get; }
        public string Information { get; }
        public string Json { get; }
        public string? SystemName { get; }
        public bool HasSystem => !string.IsNullOrEmpty(SystemName);
        public string DisplayTime => TimeStamp.ToLocalTime().ToString("G");
        public string GameTime => Loc.Format($"{TimeStamp:HH:mm:ss} game time");

        public static HistoryEntry FromLive(JournalEntry entry)
        {
            var source = entry.OriginalEvent ?? entry.EventData.OriginalEvent;
            return new(entry.Filename, entry.Offset, DateTime.SpecifyKind(entry.TimeStamp, DateTimeKind.Utc), entry.EventType,
                       entry.RawJson ?? source?.ToString(Formatting.None) ?? string.Empty, entry.EventData, source);
        }

        public static HistoryEntry FromDatabase(JournalEntryDTO entry)
        {
            JournalEventArgs? args = null;
            try
            {
                args = JournalWatcher.GetEventData(entry.EventData);
            }
            catch (Exception)
            {
                // One bad entry shouldn't stop the page loading
            }

            return new(entry.Filename, entry.Offset, entry.TimeStamp, (JournalTypeEnum)entry.EventTypeId, entry.EventData, args, args?.OriginalEvent);
        }

        public bool Matches(string search)
            => EventName.Contains(search, StringComparison.CurrentCultureIgnoreCase)
            || Information.Contains(search, StringComparison.CurrentCultureIgnoreCase);

        public override string ToString()
            => string.Join(" | ", new[] { DisplayTime, EventName, Information }.Where(x => x.Length > 0));

        private static string? GetText(JObject? source, string name)
            => source?[name] is JValue { Type: JTokenType.String } value ? (string?)value : null;
    }
}
