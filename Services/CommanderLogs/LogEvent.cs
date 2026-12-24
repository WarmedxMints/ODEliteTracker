using EliteJournalReader;
using Newtonsoft.Json.Linq;
using System.Text;
using System.Text.Json;

namespace ODEliteTracker.Services.CommanderLogs
{
    /// <summary>
    /// The plain values of a journal event, read without making the whole event.
    /// The text can stop part way, as what the logs need from the largest events is near the start.
    /// </summary>
    public sealed class LogEvent(JournalTypeEnum type, DateTime time, string filename, long offset, string json)
    {
        private readonly Dictionary<string, string> values = Read(json);

        public JournalTypeEnum Type { get; } = type;
        public DateTime Time { get; } = time;
        public string Filename { get; } = filename;
        public long Offset { get; } = offset;

        public string this[string name] => values.GetValueOrDefault(name) ?? string.Empty;
        public bool Has(string name) => values.ContainsKey(name);
        public bool IsTrue(string name) => this[name] == bool.TrueString;
        public long GetNumber(string name) => double.TryParse(this[name], System.Globalization.CultureInfo.InvariantCulture, out var value) ? (long)value : 0;
        public ulong GetId(string name) => ulong.TryParse(this[name], out var value) ? value : 0;
        public DateTime? GetTime(string name)
            => DateTime.TryParse(this[name], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var value) ? value : null;

        /// <summary>The three numbers of a position, or a list written as JSON.</summary>
        public JArray? GetList(string name)
        {
            if (!Has(name))
                return null;
            try
            {
                return JArray.Parse(this[name]);
            }
            catch (Newtonsoft.Json.JsonException)
            {
                return null;
            }
        }

        private static Dictionary<string, string> Read(string json)
        {
            var found = new Dictionary<string, string>(StringComparer.Ordinal);
            var bytes = Encoding.UTF8.GetBytes(json);
            var reader = new Utf8JsonReader(bytes, isFinalBlock: false, default);

            try
            {
                string? name = null;
                while (reader.Read())
                {
                    switch (reader.TokenType)
                    {
                        case JsonTokenType.PropertyName:
                            name = reader.GetString();
                            break;
                        case JsonTokenType.StartArray or JsonTokenType.StartObject when name is not null:
                            var start = (int)reader.TokenStartIndex;
                            if (!reader.TrySkip())
                                return found;
                            found[name] = Encoding.UTF8.GetString(bytes, start, (int)reader.BytesConsumed - start);
                            break;
                        case JsonTokenType.String when name is not null:
                            found[name] = reader.GetString() ?? string.Empty;
                            break;
                        case JsonTokenType.Number when name is not null:
                            found[name] = Encoding.UTF8.GetString(reader.ValueSpan);
                            break;
                        case JsonTokenType.True or JsonTokenType.False when name is not null:
                            found[name] = reader.GetBoolean().ToString();
                            break;
                    }
                }
            }
            catch (JsonException)
            {
                // What came before the damage is still good
            }
            return found;
        }
    }
}
