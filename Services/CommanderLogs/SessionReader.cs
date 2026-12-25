using ODEliteTracker.Database;
using ODEliteTracker.Models.CommanderLogs;

namespace ODEliteTracker.Services.CommanderLogs
{
    /// <summary>Follows one commander's current session, starting again when they restart the game. Not thread safe.</summary>
    public sealed class SessionReader(ODEliteTrackerDatabaseProvider database, int commanderId, Func<string, string?> getCarrierName)
    {
        private SessionJournal? journal;
        private SessionLogBuilder? session;

        /// <param name="filename">The file of the newest live event, or null if there hasn't been one.</param>
        /// <returns>Null if there is nothing new.</returns>
        public SessionLog? Read(string? filename)
        {
            if (journal is null)
                filename ??= database.GetLatestFilename(commanderId);

            if (filename is not null && journal?.Contains(filename) != true)
            {
                var commander = database.GetCommander(commanderId);
                journal = new(commander?.JournalPath ?? string.Empty, filename);
                session = new(getCarrierName, commander is null ? null : SessionHistory.GetGameName(commander.Name));
            }
            if (journal is null || session is null)
                return null;

            var lines = journal.ReadNew();
            // Without the files there is only what was saved
            if (lines is null && session.IsEmpty && filename is not null)
                lines = database.GetFileEvents(commanderId, SessionJournal.GetSession(filename));
            if (lines is null || lines.Count == 0)
                return null;

            foreach (var line in lines)
                session.Add(line);
            return session.IsEmpty ? null : session.Build();
        }
    }
}
