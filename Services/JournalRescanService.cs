using EliteJournalReader;
using ODEliteTracker.Database;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using System.Collections.Concurrent;
using System.IO;
using System.Text;

namespace ODEliteTracker.Services
{
    /// <param name="Failed">Journals that couldn't be read or saved</param>
    public sealed record RescanResult(int Journals, int Added, int Removed, int Failed);

    /// <summary>
    /// Reads every journal in the journal folders again, adds what the database doesn't have and removes what it has twice.
    /// Journals that are no longer there are left alone.
    /// </summary>
    public sealed class JournalRescanService(IODDatabaseProvider databaseProvider, AppLogService appLog)
    {
        private const string logName = "Rescan";
        private const int readers = 4;
        private readonly ODEliteTrackerDatabaseProvider database = (ODEliteTrackerDatabaseProvider)databaseProvider;

        /// <param name="progress">How much has been checked, as a percentage</param>
        public Task<RescanResult> Rescan(IProgress<int> progress) => Task.Run(async () =>
        {
            var saved = await database.GetJournalFilenames();
            // Any that were never read are read when the commander is loaded again
            var journals = (await database.GetAllJournalCommanders(true))
                .Select(x => x.JournalPath)
                .Append(JournalPath.GetJournalPath())
                .Where(Directory.Exists)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .SelectMany(x => Directory.EnumerateFiles(x!, "Journal*.log"))
                .Where(x => saved.Contains(Path.GetFileName(x)))
                .DistinctBy(Path.GetFileName)
                .ToList();

            var wrong = new ConcurrentBag<string>();
            var failed = 0;
            var done = 0;
            void Failed(string path, Exception ex)
            {
                Interlocked.Increment(ref failed);
                appLog.Error(logName, $"Couldn't rescan {Path.GetFileName(path)}", ex);
            }

            // Nearly all of them are fine, which can be told without reading everything in them
            Parallel.ForEach(journals, new ParallelOptions { MaxDegreeOfParallelism = readers }, path =>
            {
                try
                {
                    if (!Matches(GetLines(path), database.GetSavedPlaces(Path.GetFileName(path))))
                        wrong.Add(path);
                }
                catch (Exception ex)
                {
                    Failed(path, ex);
                }
                progress.Report(Interlocked.Increment(ref done) * 90 / journals.Count);
            });

            var importer = new JournalImporter(database, _ => string.Empty);
            int added = 0, removed = 0, repaired = 0;
            foreach (var path in wrong.Order())
            {
                try
                {
                    var name = Path.GetFileName(path);
                    var (entries, _) = importer.Read(name, GetLines(path).Select(x => new StoredJournalEvent(x.Offset, x.Text, string.Empty)));
                    var change = database.CorrectJournal(name, entries);
                    added += change.Added;
                    removed += change.Removed;
                }
                catch (Exception ex)
                {
                    Failed(path, ex);
                }
                progress.Report(90 + ++repaired * 10 / wrong.Count);
            }

            appLog.Activity(logName, $"Checked {journals.Count:N0} journals, added {added:N0} and removed {removed:N0} entries");
            return new RescanResult(journals.Count, added, removed, failed);
        });

        /// <summary>Whole lines, and how many characters into the file they start. The game can still be writing the last one.</summary>
        private static IEnumerable<(long Offset, string Text)> GetLines(string path)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.SequentialScan);
            using var reader = new StreamReader(file, Encoding.UTF8);
            var buffer = new char[65536];
            var line = new StringBuilder();
            long start = 0;
            for (int read; (read = reader.Read(buffer, 0, buffer.Length)) > 0;)
            {
                for (var at = 0; at < read;)
                {
                    var length = buffer.AsSpan(at, read - at).IndexOfAny('\r', '\n');
                    if (length < 0)
                    {
                        line.Append(buffer, at, read - at);
                        break;
                    }
                    line.Append(buffer, at, length);
                    if (line.Length > 0)
                        yield return (start, line.ToString());
                    start += line.Length + 1;
                    line.Clear();
                    at += length + 1;
                }
            }
            if (line.Length > 0 && line[^1] == '}')
                yield return (start, line.ToString());
        }

        /// <summary>If everything that is always saved is where it should be, and nothing else is there.</summary>
        private static bool Matches(IEnumerable<(long Offset, string Text)> lines, Dictionary<long, int> saved)
        {
            var found = 0;
            foreach (var (offset, text) in lines)
            {
                if (GetEventType(text) is not { } type || !ODEliteTrackerDatabaseProvider.IsAlwaysSaved(type))
                    continue;
                if (saved.GetValueOrDefault(offset, -1) != (int)type)
                    return false;
                found++;
            }
            return found == saved.Values.Count(x => ODEliteTrackerDatabaseProvider.IsAlwaysSaved((JournalTypeEnum)x));
        }

        private static JournalTypeEnum? GetEventType(string line)
        {
            const string key = "\"event\":";
            var at = line.IndexOf(key, StringComparison.Ordinal);
            if (at < 0)
                return null;
            var rest = line.AsSpan(at + key.Length).TrimStart(" \"");
            var end = rest.IndexOf('"');
            return end > 0 && Enum.TryParse<JournalTypeEnum>(rest[..end], out var type) ? type : null;
        }
    }
}
