using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Database;
using ODEliteTracker.Models.CommanderLogs;

namespace ODEliteTracker.Services.CommanderLogs
{
    /// <summary>Finds a commander's sessions, and reads them again.</summary>
    public sealed class SessionHistory(ODEliteTrackerDatabaseProvider database, int commanderId, Func<string, string?> getCarrierName)
    {
        private const string LegacyEnd = " (Legacy)";
        // Nothing gets done in less, it is mostly the game being started twice
        private static readonly TimeSpan shortest = TimeSpan.FromMinutes(1);

        /// <summary>The name as the journal has it.</summary>
        public static string GetGameName(string commander) => commander.EndsWith(LegacyEnd, StringComparison.Ordinal) ? commander[..^LegacyEnd.Length] : commander;

        /// <summary>Every session in the saved journals, newest first.</summary>
        /// <param name="unsaved">Any that may not be saved yet.</param>
        public List<SessionHistoryRow> GetSessions(IReadOnlyList<SessionLogin> unsaved)
        {
            var rows = new List<SessionHistoryRow>();

            // There is a login each time they come back from the main menu
            foreach (var logins in database.GetLogins(commanderId).Concat(unsaved).GroupBy(x => x.Session, StringComparer.OrdinalIgnoreCase))
            {
                var start = logins.Min(x => x.Time);
                var length = logins.Max(x => x.Ended) - start;
                if (length < shortest)
                    continue;

                var ships = logins.Select(x => ReadLogin(x.EventData)).ToList();
                rows.Add(new()
                {
                    Time = start,
                    Order = rows.Count,
                    SystemName = string.Empty,
                    StationName = string.Empty,
                    Session = logins.Key,
                    Length = length,
                    Ship = ships.Select(x => x.Ship).FirstOrDefault(x => x.Length > 0) ?? string.Empty,
                    Mode = string.Join(", ", ships.Select(x => x.Mode).Where(x => x.Length > 0).Distinct())
                });
            }
            return [.. rows.OrderByDescending(x => x.Time)];
        }

        /// <returns>Null if there is nothing left of it.</returns>
        public SessionLog? Read(string session, CancellationToken ct)
        {
            var commander = database.GetCommander(commanderId);
            var builder = Add(new SessionJournal(commander?.JournalPath ?? string.Empty, session + "01.log").ReadNew(), commander?.Name, ct);
            // Without the files there is only what was saved
            if (builder.IsEmpty)
                builder = Add(database.GetFileEvents(commanderId, session), null, ct);
            return builder.IsEmpty ? null : builder.Build(true);
        }

        private SessionLogBuilder Add(List<string>? lines, string? commander, CancellationToken ct)
        {
            var builder = new SessionLogBuilder(getCarrierName, commander is null ? null : GetGameName(commander));
            foreach (var line in lines ?? [])
            {
                ct.ThrowIfCancellationRequested();
                builder.Add(line);
            }
            return builder;
        }

        private static (string Ship, string Mode) ReadLogin(string json)
        {
            try
            {
                var login = JObject.Parse(json);
                var name = ((string?)login["ShipName"])?.Trim();
                return (string.IsNullOrEmpty(name) ? LogNames.GetTarget((string?)login["Ship"], (string?)login["Ship_Localised"]) : name,
                        (string?)login["Group"] is { Length: > 0 } group ? group : (string?)login["GameMode"] ?? string.Empty);
            }
            catch (JsonException)
            {
                return (string.Empty, string.Empty);
            }
        }
    }
}
