using Microsoft.Data.Sqlite;
using ODEliteTracker.Database;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using System.IO;

namespace ODEliteTracker.Services
{
    /// <param name="Files">Journals that only OD Explorer has, oldest first. Any that are in the journal folder are quicker to read from there.</param>
    /// <param name="IgnoredSystems">How many it has that aren't ignored here</param>
    /// <param name="Size">Of its database, in bytes</param>
    public sealed record OdExplorerContents(IReadOnlyList<string> Files, DateTime Oldest, DateTime Newest, int IgnoredSystems, long Size)
    {
        public bool HasAnythingNew => Files.Count > 0 || IgnoredSystems > 0;
    }

    /// <summary>Brings over what OD Explorer saved. Its database is only read, unless it is asked to be deleted.</summary>
    public sealed class OdExplorerImportService(IODDatabaseProvider databaseProvider, AppLogService appLog)
    {
        private const string logName = "OD Explorer Import";
        private const int filesAtOnce = 32;
        private static readonly int readers = Math.Clamp(Environment.ProcessorCount / 2, 1, 6);
        private readonly ODEliteTrackerDatabaseProvider database = (ODEliteTrackerDatabaseProvider)databaseProvider;

        public string DatabasePath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OD Explorer", "ODExplorer.db");

        public bool Exists => File.Exists(DatabasePath);

        private SqliteConnection Open()
        {
            // Not pooled, or the file would stay open and couldn't be deleted
            var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DatabasePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            connection.Open();
            return connection;
        }

        /// <summary>Null when there is no database, or it couldn't be read.</summary>
        public async Task<OdExplorerContents?> Check()
        {
            if (!Exists)
                return null;

            try
            {
                return await Task.Run(async () =>
                {
                    using var connection = Open();
                    var have = await database.GetJournalFilenames();
                    foreach (var folder in (await database.GetAllJournalCommanders(true)).Select(x => x.JournalPath).Append(JournalPath.GetJournalPath()).Distinct(StringComparer.OrdinalIgnoreCase))
                        have.UnionWith(GetJournals(folder));

                    var files = new List<(string Name, DateTime Time)>();
                    foreach (var name in GetFilenames(connection).Where(x => !have.Contains(x)))
                    {
                        using var command = connection.CreateCommand();
                        command.CommandText = "SELECT TimeStamp FROM JournalEntries WHERE Filename = $file ORDER BY Offset LIMIT 1";
                        command.Parameters.AddWithValue("$file", name);
                        using var reader = command.ExecuteReader();
                        if (reader.Read())
                            files.Add((name, reader.GetDateTime(0)));
                    }
                    files.Sort((x, y) => x.Time.CompareTo(y.Time));

                    var ignored = await GetNewIgnoredSystems(connection);
                    return new OdExplorerContents([.. files.Select(x => x.Name)],
                                                  files.Count == 0 ? default : files[0].Time,
                                                  files.Count == 0 ? default : files[^1].Time,
                                                  ignored.Count,
                                                  GetFiles().Sum(x => x.Length));
                });
            }
            catch (Exception ex)
            {
                appLog.Error(logName, "Failed to read OD Explorer's database", ex);
                return null;
            }
        }

        /// <returns>False if any of it couldn't be brought over. What could is still saved.</returns>
        public async Task<bool> Import(OdExplorerContents contents, IProgress<int> progress)
        {
            try
            {
                return await Task.Run(async () =>
                {
                    using var connection = Open();
                    var commanders = GetCommanders(connection);
                    var folders = commanders.Values.GroupBy(x => x.Name).ToDictionary(x => x.Key, x => x.First().Folder, StringComparer.OrdinalIgnoreCase);
                    var importer = new JournalImporter(database, name => GetFolder(folders.GetValueOrDefault(name)));
                    var ok = true;

                    // Working out what is in them takes most of the time, so that is done for a few at once
                    var done = 0;
                    foreach (var files in contents.Files.Chunk(filesAtOnce))
                    {
                        var stored = files.Select(x => (Name: x, Events: GetEvents(connection, x, commanders).ToList())).ToList();
                        foreach (var (name, (entries, commander)) in stored.AsParallel().AsOrdered().WithDegreeOfParallelism(readers).Select(x => (x.Name, importer.Read(x.Name, x.Events))).ToList())
                            importer.Add(name, entries, commander);
                        done += files.Length;
                        progress.Report(done * 100 / contents.Files.Count);
                    }
                    importer.Save();

                    if (importer.Failed > 0)
                    {
                        appLog.Error(logName, $"{importer.Failed:N0} lines couldn't be read", null);
                        ok = false;
                    }

                    var known = (await database.GetAllJournalCommanders(true)).ToDictionary(x => x.Name, x => x.MigratedTo > 0 ? x.MigratedTo : x.Id, StringComparer.OrdinalIgnoreCase);
                    foreach (var (address, name, commander) in await GetNewIgnoredSystems(connection))
                    {
                        if (!known.TryGetValue(commander, out var id))
                        {
                            // Its journals are still to be read, which finds it again by name
                            id = database.AddCommander(new(-1, commander, GetFolder(folders.GetValueOrDefault(commander)), string.Empty, false, true, -1, -1)).Id;
                            known[commander] = id;
                        }
                        await database.AddIgnoreSystem(address, name, id);
                    }

                    appLog.Activity(logName, $"Imported {contents.Files.Count:N0} journals and {contents.IgnoredSystems:N0} ignored systems");
                    return ok;
                });
            }
            catch (Exception ex)
            {
                appLog.Error(logName, "Failed to import from OD Explorer", ex);
                return false;
            }
        }

        /// <returns>False if it is still in use, most likely by OD Explorer</returns>
        public bool Delete()
        {
            try
            {
                // The database first. If that is in use nothing has been lost
                foreach (var file in GetFiles())
                    file.Delete();
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                appLog.Error(logName, "Failed to delete OD Explorer's database", ex);
                return false;
            }
        }

        private IEnumerable<FileInfo> GetFiles() => new[] { "", "-wal", "-shm" }.Select(x => new FileInfo(DatabasePath + x)).Where(x => x.Exists);

        private static IEnumerable<string> GetJournals(string? folder)
            => Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "Journal*.log").Select(x => Path.GetFileName(x)) : [];

        /// <summary>Where OD Explorer read them from, if they are still there.</summary>
        private static string GetFolder(string? folder) => GetJournals(folder).Any() ? folder! : JournalPath.GetJournalPath() ?? string.Empty;

        private static List<string> GetFilenames(SqliteConnection connection)
        {
            using var command = connection.CreateCommand();
            command.CommandText = ODEliteTrackerDatabaseProvider.JournalFilenamesSql;
            using var reader = command.ExecuteReader();
            var ret = new List<string>();
            while (reader.Read())
                ret.Add(reader.GetString(0));
            return ret;
        }

        private static Dictionary<int, (string Name, string Folder)> GetCommanders(SqliteConnection connection)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT Id, Name, JournalDir FROM JournalCommanders";
            using var reader = command.ExecuteReader();
            var ret = new Dictionary<int, (string, string)>();
            while (reader.Read())
                ret[reader.GetInt32(0)] = (reader.GetString(1), reader.GetString(2));
            return ret;
        }

        private static IEnumerable<StoredJournalEvent> GetEvents(SqliteConnection connection, string file, Dictionary<int, (string Name, string Folder)> commanders)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT Offset, EventData, CommanderID FROM JournalEntries WHERE Filename = $file ORDER BY Offset";
            command.Parameters.AddWithValue("$file", file);
            using var reader = command.ExecuteReader();
            while (reader.Read())
                yield return new(reader.GetInt64(0), reader.GetString(1), commanders.GetValueOrDefault(reader.GetInt32(2)).Name ?? string.Empty);
        }

        private async Task<List<(ulong Address, string Name, string Commander)>> GetNewIgnoredSystems(SqliteConnection connection)
        {
            var have = new Dictionary<string, HashSet<ulong>>(StringComparer.OrdinalIgnoreCase);
            foreach (var commander in await database.GetAllJournalCommanders(true))
                have[commander.Name] = [.. database.GetIgnoredCartoSystems(commander.MigratedTo > 0 ? commander.MigratedTo : commander.Id).Select(x => x.Address)];

            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT s.Address, s.Name, c.Name
                FROM CommanderIgnoredSystems x
                JOIN CartoIgnoredSystems s ON s.Address = x.CartoIgnoredSystemsDTOAddress
                JOIN JournalCommanders c ON c.Id = x.CommandersId
                """;
            using var reader = command.ExecuteReader();
            var ret = new List<(ulong, string, string)>();
            while (reader.Read())
            {
                var address = (ulong)reader.GetInt64(0);
                if (have.GetValueOrDefault(reader.GetString(2))?.Contains(address) != true)
                    ret.Add((address, reader.GetString(1), reader.GetString(2)));
            }
            return ret;
        }
    }
}
