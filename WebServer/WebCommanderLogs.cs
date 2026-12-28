using EliteJournalReader;
using ODEliteTracker.Database;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.CommanderLogs;
using ODEliteTracker.Services.CommanderLogs;
using ODEliteTracker.Stores;
using ODJournalDatabase.Database.Interfaces;

namespace ODEliteTracker.WebServer
{
    /// <summary>
    /// The session and statistics of the Commander Logs view, for the web page. Nothing is read until a browser asks,
    /// and then only what is new. Call it on the UI thread, one call at a time. The files are read on another.
    /// </summary>
    public sealed class WebCommanderLogs(HistoryStore history, SettingsStore settings, SharedDataStore shared, IODDatabaseProvider database)
    {
        private static readonly SessionDto noSession = new(string.Empty, [], [], [], [], []);

        private readonly ODEliteTrackerDatabaseProvider database = (ODEliteTrackerDatabaseProvider)database;

        private int commanderId = -1;
        private SessionReader? reader;
        private SessionDto session = noSession;
        private StatisticsDto? statistics;
        private (string Filename, long Offset)? statisticsKey;

        /// <summary>Null while the journals are loading.</summary>
        public async Task<object?> SessionAsync()
        {
            if (!CheckCommander())
                return null;

            var id = commanderId;
            var current = reader ??= new(database, id, shared.GetCarrierName);
            var filename = history.GetLiveEntries().LastOrDefault()?.Key.Filename;
            SessionLog? log = null;
            // The rest of the page is in English
            await Task.Run(() => Loc.InEnglish(() =>
            {
                log = current.Read(filename);
                return null;
            }));

            // Another commander was chosen while it was reading
            if (!CheckCommander() || id != commanderId || current != reader)
                return null;

            if (log is not null)
                session = new(log.Summary, log.Tiles, log.Kills, log.Thargoids, log.Trades, log.Groups);
            return session;
        }

        /// <summary>Null while the journals are loading.</summary>
        public async Task<object?> StatisticsAsync()
        {
            if (!CheckCommander())
                return null;

            var id = commanderId;
            var live = history.GetLiveEntries().LastOrDefault(x => x.EventType == JournalTypeEnum.Statistics);
            if (statistics is not null && live?.Key == statisticsKey)
                return statistics;

            StatisticsDto? result = null;
            await Task.Run(() =>
            {
                var (json, time) = live is not null ? (live.Json, live.TimeStamp)
                    : database.GetLatestEvent(id, JournalTypeEnum.Statistics) is { } saved ? (saved.EventData, saved.TimeStamp)
                    : (string.Empty, default);
                Loc.InEnglish(() =>
                {
                    result = json.Length == 0 ? new(null, []) : new(DateTime.SpecifyKind(time, DateTimeKind.Utc), GameStatistics.Read(json));
                    return null;
                });
            });

            if (!CheckCommander() || id != commanderId)
                return null;

            statisticsKey = live?.Key;
            return statistics = result;
        }

        /// <returns>False while the journals are loading.</returns>
        private bool CheckCommander()
        {
            if (history.IsLive && commanderId == settings.SelectedCommanderID)
                return true;

            commanderId = history.IsLive ? settings.SelectedCommanderID : -1;
            reader = null;
            session = noSession;
            statistics = null;
            statisticsKey = null;
            return history.IsLive;
        }
    }
}
