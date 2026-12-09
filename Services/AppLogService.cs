using NLog;
using ODMVVM.Events;
using System.Collections.Concurrent;

namespace ODEliteTracker.Services
{
    public enum AppLogLevel
    {
        /// <summary>UI-only activity feed (not written to NLog files).</summary>
        Activity,
        Info,
        Warning,
        Error
    }

    public sealed record AppLogEntry(
        string Category,
        AppLogLevel Level,
        string Message,
        DateTime TimestampUtc,
        Exception? Exception = null)
    {
        public string DisplayTime => TimestampUtc.ToLocalTime().ToString("HH:mm:ss");
        public bool IsError => Level == AppLogLevel.Error;
    }

    public sealed class AppLogService
    {
        private const int MaxEntries = 250;
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private readonly ConcurrentQueue<AppLogEntry> _entries = new();
        private readonly ConcurrentDictionary<string, AppLogEntry> _latestByCategory = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Fires on the UI thread whenever a new message or error is logged.</summary>
        public ODEventHandler<AppLogEntry> MessageLogged = new();

        public IReadOnlyList<AppLogEntry> GetHistory() => [.. _entries];

        public AppLogEntry? GetLatestForCategory(string category)
            => _latestByCategory.TryGetValue(category, out var entry) ? entry : null;

        /// <summary>Logs routine activity to the UI feed without writing to NLog.</summary>
        public void Activity(string category, string message)
            => Log(category, AppLogLevel.Activity, message);

        public void Info(string category, string message)
            => Log(category, AppLogLevel.Info, message);

        public void Warn(string category, string message)
            => Log(category, AppLogLevel.Warning, message);

        public void Error(string category, string message, Exception? ex = null)
            => Log(category, AppLogLevel.Error, message, ex);

        public void Log(string category, AppLogLevel level, string message, Exception? ex = null)
        {
            var entry = new AppLogEntry(category, level, message, DateTime.UtcNow, ex);

            _latestByCategory[category] = entry;
            _entries.Enqueue(entry);

            while (_entries.Count > MaxEntries)
            {
                _entries.TryDequeue(out _);
            }

            if (level != AppLogLevel.Activity)
            {
                WriteToNLog(entry);
            }

            MessageLogged.Invoke(this, entry);
        }

        private static void WriteToNLog(AppLogEntry entry)
        {
            var formatted = $"[{entry.Category}] {entry.Message}";
            switch (entry.Level)
            {
                case AppLogLevel.Info:
                    Logger.Info(formatted);
                    break;
                case AppLogLevel.Warning:
                    Logger.Warn(formatted);
                    break;
                case AppLogLevel.Error:
                    if (entry.Exception != null)
                        Logger.Error(entry.Exception, formatted);
                    else
                        Logger.Error(formatted);
                    break;
            }
        }
    }
}
