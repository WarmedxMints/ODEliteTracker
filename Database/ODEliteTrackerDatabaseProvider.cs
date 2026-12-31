using EFCore.BulkExtensions;
using EliteJournalReader;
using EliteJournalReader.Events;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NLog.Config;
using ODEliteTracker.Database.DTOs;
using ODEliteTracker.Extensions;
using ODEliteTracker.Models.Bookmarks;
using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.Colonisation.Planner;
using ODEliteTracker.Models.CommanderLogs;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Spansh;
using ODMVVM.Models.Influence;
using ODEliteTracker.Services;
using ODEliteTracker.ViewModels.ModelViews.Bookmarks;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODJournalDatabase.Database.DTOs;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Helpers.IO;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using static System.Net.WebRequestMethods;
using BGSIgnoredSystems = ODEliteTracker.Models.BGS.BGSIgnoredSystems;

namespace ODEliteTracker.Database
{
    public sealed partial class ODEliteTrackerDatabaseProvider(ODEliteTrackerDbContextFactory contextFactory, AppLogService appLog) : IODDatabaseProvider
    {
        private readonly ODEliteTrackerDbContextFactory _contextFactory = contextFactory;
        private readonly AppLogService appLog = appLog;
        private static readonly string _bulkInsertPragmaSql =
            (GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024L * 1024 * 1024)) switch
            {
                <= 4 => "PRAGMA cache_size = -32768; PRAGMA temp_store = MEMORY;",   // 32 MB on 4 GB VMs/laptops
                <= 8 => "PRAGMA cache_size = -65536; PRAGMA temp_store = MEMORY;",   // 64 MB on 8 GB VMs/laptops
                _ => "PRAGMA cache_size = -262144; PRAGMA temp_store = MEMORY;"   // 256 MB on 16+ GB desktops
            };

        #region Commander Methods
        private static JournalCommander MapToCommander(JournalCommanderDTO dto) =>
                                                                        new(dto.Id,
                                                                            dto.Name,
                                                                            dto.JournalDir,
                                                                            dto.LastFile,
                                                                            dto.IsHidden,
                                                                            dto.UseCAPI,
                                                                            dto.MigratedTo,
                                                                            dto.UseEDDN,
                                                                            dto.UseEDSM,
                                                                            dto.EdsmCommanderName,
                                                                            dto.EdsmApiKey,
                                                                            dto.UseInara,
                                                                            dto.InaraCommanderName,
                                                                            dto.InaraApiKey)
                                                                        {
                                                                            LastEdsmSyncUtc = dto.LastEdsmSyncUtc,
                                                                            LastInaraSyncUtc = dto.LastInaraSyncUtc
                                                                        };
        public async Task<List<JournalCommander>> GetAllJournalCommanders(bool includeHidden = false)
        {
            using var context = _contextFactory.CreateDbContext();

            if (!await context.JournalCommanders.AnyAsync())
                return [];

            var query = context.JournalCommanders.AsQueryable();

            if (!includeHidden)
            {
                query = query.Where(x => !x.IsHidden);
            }

            var dtos = await query.ToListAsync();

            var ordered = dtos
                .Select(MapToCommander)
                .OrderBy(x => x.IsLegacy)
                .ThenBy(x => x.Name);

            return [.. ordered];
        }

        public JournalCommander AddCommander(JournalCommander cmdr,
                                             bool updateHidden = false,
                                             bool updateCAPI = false,
                                             bool updateEDDN = false,
                                             bool updateEDSM = false,
                                             bool updateInara = false)
        {
            using var context = _contextFactory.CreateDbContext();

            var known = context.JournalCommanders.FirstOrDefault(x => string.Equals(x.Name, cmdr.Name));

            if (known == null)
            {
                known = new JournalCommanderDTO
                {
                    Name = cmdr.Name,
                    LastFile = cmdr.LastFile ?? string.Empty,
                    JournalDir = cmdr.JournalPath ?? string.Empty,
                    IsHidden = cmdr.IsHidden,
                    UseCAPI = cmdr.UseCAPI,
                    UseEDDN = cmdr.UseEddn,
                    UseEDSM = cmdr.UseEdsm,
                    EdsmCommanderName = cmdr.EdsmCommanderName ?? string.Empty,
                    EdsmApiKey = cmdr.EdsmApiKey ?? string.Empty,
                    UseInara = cmdr.UseInara,
                    InaraCommanderName = cmdr.InaraCommanderName ?? string.Empty,
                    InaraApiKey = cmdr.InaraApiKey ?? string.Empty
                };
                context.JournalCommanders.Add(known);
                context.SaveChanges();
                return MapToCommander(known);
            }

            known.LastFile = cmdr.LastFile ?? string.Empty;
            known.JournalDir = cmdr.JournalPath ?? string.Empty;
            known.Name = cmdr.Name;

            if (updateHidden)
                known.IsHidden = cmdr.IsHidden;
            if (updateCAPI)
                known.UseCAPI = cmdr.UseCAPI;
            if (updateEDDN)
                known.UseEDDN = cmdr.UseEddn;
            if (updateEDSM)
            {
                known.UseEDSM = cmdr.UseEdsm;
                known.EdsmCommanderName = cmdr.EdsmCommanderName ?? string.Empty;
                known.EdsmApiKey = cmdr.EdsmApiKey ?? string.Empty;
            }
            if (updateInara)
            {
                known.UseInara = cmdr.UseInara;
                known.InaraCommanderName = cmdr.InaraCommanderName ?? string.Empty;
                known.InaraApiKey = cmdr.InaraApiKey ?? string.Empty;
            }

            context.SaveChanges();

            // If migrated, return the target commander instead
            if (known.MigratedTo > 0)
            {
                var newCommander = context.JournalCommanders.FirstOrDefault(x => x.Id == known.MigratedTo);
                if (newCommander != null)
                {
                    return MapToCommander(newCommander);
                }
            }

            return MapToCommander(known);
        }

        public JournalCommander? GetCommander(int cmdrId)
        {
            using var context = _contextFactory.CreateDbContext();

            var known = context.JournalCommanders.FirstOrDefault(x => x.Id == cmdrId);
            return known is null ? null : MapToCommander(known);
        }

        public void UpdateCommanderInaraSync(int commanderId, DateTime syncedUtc)
        {
            if (commanderId <= 0)
                return;

            using var context = _contextFactory.CreateDbContext();
            context.JournalCommanders
                .Where(c => c.Id == commanderId)
                .ExecuteUpdate(setters => setters.SetProperty(c => c.LastInaraSyncUtc, syncedUtc));
        }
        public async Task DeleteCommander(int commanderID)
        {
            using var context = _contextFactory.CreateDbContext();

            var cmdr = context.JournalCommanders.FirstOrDefault(x => x.Id == commanderID);

            if (cmdr == null)
            {
                return;
            }

            await context.JournalEntries.Where(x => x.CommanderID == commanderID).ExecuteDeleteAsync().ConfigureAwait(true);
            await context.IgnoredBounties.Where(x => x.CommanderID == commanderID).ExecuteDeleteAsync().ConfigureAwait(true);
            await context.SpanshRoutes.Where(x => x.CommanderID == commanderID).ExecuteDeleteAsync().ConfigureAwait(true);
            await context.WatchedMarkets.Where(x => x.CommanderID == commanderID).ExecuteDeleteAsync().ConfigureAwait(true);
            await context.ColonyPlans.Where(x => x.CommanderID == commanderID).ExecuteDeleteAsync().ConfigureAwait(true);
            await context.RouteBucketSystems.Where(x => x.CommanderID == commanderID).ExecuteDeleteAsync().ConfigureAwait(true);
            await context.MarkedOrganics.Where(x => x.CommanderID == commanderID).ExecuteDeleteAsync().ConfigureAwait(true);

            context.JournalCommanders.Remove(cmdr);

            var migratedCommander = context.JournalCommanders.FirstOrDefault(x => x.MigratedTo == cmdr.Id);

            if (migratedCommander != null)
            {
                context.JournalCommanders.Remove(migratedCommander);
                await context.JournalEntries.Where(x => x.CommanderID == migratedCommander.Id).ExecuteDeleteAsync().ConfigureAwait(true);
                await context.IgnoredBounties.Where(x => x.CommanderID == migratedCommander.Id).ExecuteDeleteAsync().ConfigureAwait(true);
                await context.SpanshRoutes.Where(x => x.CommanderID == migratedCommander.Id).ExecuteDeleteAsync().ConfigureAwait(true);
                await context.WatchedMarkets.Where(x => x.CommanderID == migratedCommander.Id).ExecuteDeleteAsync().ConfigureAwait(true);
                await context.ColonyPlans.Where(x => x.CommanderID == migratedCommander.Id).ExecuteDeleteAsync().ConfigureAwait(true);
                await context.RouteBucketSystems.Where(x => x.CommanderID == migratedCommander.Id).ExecuteDeleteAsync().ConfigureAwait(true);
                await context.MarkedOrganics.Where(x => x.CommanderID == migratedCommander.Id).ExecuteDeleteAsync().ConfigureAwait(true);
            }
            await context.SaveChangesAsync(true);
        }

        public async Task<bool> MigrateCommander(int oldID, int newID)
        {
            using var context = _contextFactory.CreateDbContext();

            var oldCommander = context.JournalCommanders.FirstOrDefault(x => x.Id == oldID);
            var newCommander = context.JournalCommanders.FirstOrDefault(x => x.Id == newID);

            if (oldCommander == null || newCommander == null)
                return false;


            await context.Database.ExecuteSqlAsync(
                @$"UPDATE JournalEntries SET CommanderID = {newCommander.Id} WHERE CommanderID = {oldCommander.Id};
                UPDATE IgnoredBounties SET CommanderID = {newCommander.Id} WHERE CommanderID = {oldCommander.Id};
                UPDATE SpanshRoutes SET CommanderID = {newCommander.Id} WHERE CommanderID = {oldCommander.Id};
                UPDATE WatchedMarkets SET CommanderID = {newCommander.Id} WHERE CommanderID = {oldCommander.Id};
                UPDATE OR IGNORE ColonyPlans SET CommanderID = {newCommander.Id} WHERE CommanderID = {oldCommander.Id};
                UPDATE OR IGNORE RouteBucketSystems SET CommanderID = {newCommander.Id} WHERE CommanderID = {oldCommander.Id};
                UPDATE OR IGNORE MarkedOrganics SET CommanderID = {newCommander.Id} WHERE CommanderID = {oldCommander.Id};").ConfigureAwait(true);

            oldCommander.MigratedTo = newCommander.Id;

            await context.SaveChangesAsync();

            return true;
        }

        public void UpdateCommanderEdsmSync(int commanderId, DateTime lastSyncUtc)
        {
            using var context = _contextFactory.CreateDbContext();
            context.JournalCommanders
                .Where(x => x.Id == commanderId)
                .ExecuteUpdate(s => s.SetProperty(c => c.LastEdsmSyncUtc, lastSyncUtc));
        }
        #endregion

        #region Journal Methods
        private static readonly HashSet<int> IgnoredEventTypes =
        [
            (int)JournalTypeEnum.ReceiveText,  // 183
            (int)JournalTypeEnum.ShipTargeted, // Transient HUD target ticks
            (int)JournalTypeEnum.FuelScoop     // 5-second fuel scoop ticks
        ];

        private static readonly HashSet<int> SnapshotEventTypes =
        [
            (int)JournalTypeEnum.ShipLocker,    // 224
            (int)JournalTypeEnum.StoredModules, // 229
            (int)JournalTypeEnum.Materials,     // 136
            (int)JournalTypeEnum.StoredShips,   // 230
            (int)JournalTypeEnum.Statistics     // 228
        ];

        private static readonly HashSet<int> KeyedSnapshotEventTypes =
        [
            (int)JournalTypeEnum.Friends,
            (int)JournalTypeEnum.ColonisationConstructionDepot
        ];

        private string? _cachedOffsetsFilename;
        private HashSet<long>? _cachedFileOffsets;

        public bool HasJournalEntry(string filename, long offset)
        {
            if (!string.Equals(_cachedOffsetsFilename, filename, StringComparison.Ordinal))
            {
                _cachedOffsetsFilename = filename;
                using var context = _contextFactory.CreateDbContext();
                _cachedFileOffsets = [.. context.JournalEntries
                    .AsNoTracking()
                    .Where(x => x.Filename == filename)
                    .Select(x => x.Offset)];
            }

            return _cachedFileOffsets!.Contains(offset);
        }

        public void AddJournalEntries(List<JournalEntry> rawEntries)
        {
            if (rawEntries.Count == 0)
                return;

            // Filter out IgnoredEvents, and sort chronologically by file/offset
            var ordered = rawEntries
                .Where(x => !IgnoredEventTypes.Contains((int)x.EventType))
                .OrderBy(x => x.Filename)
                .ThenBy(x => x.Offset)
                .ToList();

            if (ordered.Count == 0)
                return;

            // Deduplicate snapshot events in-memory so we only keep the newest per (CommanderID, EventType)
            var latestSnapshots = ordered
                .Where(x => SnapshotEventTypes.Contains((int)x.EventType))
                .GroupBy(x => (x.CommanderID, EventTypeId: (int)x.EventType))
                .Select(g => g.OrderBy(x => x.TimeStamp).Last())
                .ToList();

            // Deduplicate keyed snapshot events in-memory (keeps newest per CommanderID + EventType + JSON Key)
            var latestKeyedSnapshots = ordered
                .Where(x => KeyedSnapshotEventTypes.Contains((int)x.EventType))
                .Select(x => new
                {
                    Entry = x,
                    TypeId = (int)x.EventType,
                    Key = x.EventData switch
                    {
                        FriendsEvent.FriendsEventArgs friend => friend.Name ?? string.Empty,
                        ColonisationConstructionDepotEvent.ColonisationConstructionDepotEventArgs depot => depot.MarketID.ToString(),
                        _ => (int)x.EventType == (int)JournalTypeEnum.Friends
                            ? x.OriginalEvent?["Name"]?.ToString() ?? string.Empty
                            : x.OriginalEvent?["MarketID"]?.ToString() ?? string.Empty
                    }
                })
                .GroupBy(x => (x.Entry.CommanderID, x.TypeId, x.Key))
                .Select(g => g.OrderBy(x => x.Entry.TimeStamp).Last())
                .ToList();

            using var context = _contextFactory.CreateDbContext();

            // Older journals can be read again, as what they had of these is no longer saved. They must not replace newer ones
            latestSnapshots.RemoveAll(x => context.JournalEntries
                .Any(y => y.CommanderID == x.CommanderID && y.EventTypeId == (int)x.EventType && y.TimeStamp > x.TimeStamp));
            foreach (var group in latestKeyedSnapshots.GroupBy(x => (x.Entry.CommanderID, x.TypeId)).ToList())
            {
                var saved = GetKeyedSnapshotTimes(context, group.Key.CommanderID, group.Key.TypeId);
                latestKeyedSnapshots.RemoveAll(x => x.Entry.CommanderID == group.Key.CommanderID && x.TypeId == group.Key.TypeId
                    && saved.TryGetValue(x.Key, out var time) && time > x.Entry.TimeStamp);
            }

            // Combine regular events, standard snapshots, and keyed snapshots
            var entriesToAdd = ordered
                .Where(x => !SnapshotEventTypes.Contains((int)x.EventType)
                         && !KeyedSnapshotEventTypes.Contains((int)x.EventType))
                .Concat(latestSnapshots)
                .Concat(latestKeyedSnapshots.Select(x => x.Entry))
                .OrderBy(x => x.Filename)
                .ThenBy(x => x.Offset)
                .Select(x => new JournalEntryDTO(
                    x.Filename,
                    x.Offset,
                    x.TimeStamp,
                    x.CommanderID,
                    (int)x.EventType,
                    x.RawJson ?? x.OriginalEvent?.ToString(Formatting.None) ?? string.Empty))
                .ToArray();

            if (entriesToAdd.Length == 0)
                return;

            context.Database.ExecuteSqlRaw(_bulkInsertPragmaSql);
            // Remove older snapshots in SQLite for the (CommanderID, EventTypeId) pairs being updated
            // (BulkInsertOrUpdate below puts the latest ones back). One at a time, as a batch can have more than one commander
            foreach (var snapshot in latestSnapshots)
            {
                context.JournalEntries
                    .Where(x => x.CommanderID == snapshot.CommanderID && x.EventTypeId == (int)snapshot.EventType)
                    .ExecuteDelete();
            }

            // Remove older keyed snapshots in SQLite matching the incoming keys
            if (latestKeyedSnapshots.Count > 0)
            {
                foreach (var group in latestKeyedSnapshots.GroupBy(x => (x.Entry.CommanderID, x.TypeId)))
                {
                    string jsonPath = group.Key.TypeId == (int)JournalTypeEnum.Friends ? "$.Name" : "$.MarketID";
                    var keys = group.Select(g => g.Key).Where(k => !string.IsNullOrEmpty(k)).Distinct().ToList();

                    if (keys.Count == 0)
                        continue;

                    // Parameterized IN clause to safely delete only the updated Friends / Depots
                    var paramNames = string.Join(", ", keys.Select((_, i) => $"@k{i}"));
                    var parameters = new List<object>
                    {
                        new Microsoft.Data.Sqlite.SqliteParameter("@cmdrId", group.Key.CommanderID),
                        new Microsoft.Data.Sqlite.SqliteParameter("@typeId", group.Key.TypeId)
                    };

                    for (int i = 0; i < keys.Count; i++)
                    {
                        // Parse MarketID as long if applicable so SQLite's json_extract numeric match succeeds
                        object paramVal = group.Key.TypeId == (int)JournalTypeEnum.ColonisationConstructionDepot && long.TryParse(keys[i], out var mId)
                            ? mId
                            : keys[i];

                        parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter($"@k{i}", paramVal));
                    }

                    string deleteSql = $"""
                        DELETE FROM "JournalEntries"
                        WHERE CommanderID = @cmdrId
                          AND EventTypeId = @typeId
                          AND json_extract(EventData, '{jsonPath}') IN ({paramNames});
                        """;

                    context.Database.ExecuteSqlRaw(deleteSql, parameters.ToArray());
                }
            }

            // Bulk insert the clean, deduplicated batch
            context.BulkInsertOrUpdate(entriesToAdd, new BulkConfig
            {
                BatchSize = 5000,
                SetOutputIdentity = false,
                PreserveInsertOrder = false,
                PropertiesToIncludeOnUpdate = [""]
            });
            // Clear the per-file offset cache so subsequent live writes stay fresh
            _cachedOffsetsFilename = null;
            _cachedFileOffsets = null;
        }

        /// <summary>When each saved friend or construction depot of a commander was last updated.</summary>
        private static Dictionary<string, DateTime> GetKeyedSnapshotTimes(ODEliteTrackerDbContext context, int commanderId, int typeId)
        {
            context.Database.OpenConnection();
            using var command = context.Database.GetDbConnection().CreateCommand();
            var path = typeId == (int)JournalTypeEnum.Friends ? "$.Name" : "$.MarketID";
            command.CommandText = $"SELECT CAST(json_extract(EventData, '{path}') AS TEXT), MAX(TimeStamp) FROM \"JournalEntries\" WHERE CommanderID = @cmdr AND EventTypeId = @type GROUP BY 1";
            command.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("@cmdr", commanderId));
            command.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("@type", typeId));

            var times = new Dictionary<string, DateTime>();
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (!reader.IsDBNull(0))
                    times[reader.GetString(0)] = reader.GetDateTime(1);
            }
            return times;
        }

        public async Task<List<JournalEntry>> GetAllJournalEntries(int cmdrId)
        {
            using var context = _contextFactory.CreateDbContext();

            var ret = await context.JournalEntries
                .Where(x => x.CommanderID == cmdrId)
                .OrderBy(x => x.TimeStamp)
                .ThenBy(x => x.Offset)
                .Select(x => new JournalEntry(
                    x.Filename,
                    x.Offset,
                    x.CommanderID,
                    (JournalTypeEnum)x.EventTypeId,
                    JournalWatcher.GetEventData(x.EventData),
                    null))
                .ToListAsync();

            return ret;
        }

        public async Task<List<JournalEntryDTO>> GetJournalPage(int cmdrId, IReadOnlyCollection<JournalTypeEnum> types, DateTime from, DateTime before, int count, CancellationToken ct = default)
        {
            var typeIds = types.Select(x => (int)x).Distinct().ToList();
            if (typeIds.Count == 0 || count < 1)
                return [];

            // SQLite can choose the (CommanderID, TimeStamp) index, which is slow when the wanted types are rare
            const string source = "\"JournalEntries\" INDEXED BY \"IX_JournalEntries_CommanderID_EventTypeId_TimeStamp\"";

            await using var context = _contextFactory.CreateDbContext();
            await context.Database.OpenConnectionAsync(ct);
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("@cmdr", cmdrId));
            command.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("@before", before));
            var fromParameter = new Microsoft.Data.Sqlite.SqliteParameter("@from", from);
            command.Parameters.Add(fromParameter);

            // Find where the page ends from the index alone: the newest few times of each type, merged
            command.CommandText = "SELECT TimeStamp FROM ("
                + string.Join(" UNION ALL ", typeIds.Select(id =>
                    $"SELECT * FROM (SELECT TimeStamp FROM {source} WHERE CommanderID = @cmdr AND EventTypeId = {id} "
                    + $"AND TimeStamp < @before AND TimeStamp >= @from ORDER BY TimeStamp DESC LIMIT {count})"))
                + $") ORDER BY TimeStamp DESC LIMIT 1 OFFSET {count - 1}";

            if (await command.ExecuteScalarAsync(ct) is string pageEnd)
                fromParameter.Value = pageEnd;

            command.CommandText = $"SELECT Filename, Offset, TimeStamp, EventTypeId, EventData FROM {source} "
                + $"WHERE CommanderID = @cmdr AND EventTypeId IN ({string.Join(",", typeIds)}) "
                + "AND TimeStamp < @before AND TimeStamp >= @from ORDER BY TimeStamp DESC, Filename DESC, Offset DESC";

            var entries = new List<JournalEntryDTO>();
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                entries.Add(new JournalEntryDTO(reader.GetString(0), reader.GetInt64(1), reader.GetDateTime(2),
                                                cmdrId, reader.GetInt32(3), reader.GetString(4)));
            }
            return entries;
        }

        /// <summary>
        /// Reads every event of the types between two times, one type after another and oldest first within each.
        /// Sorting them together would need all of them in memory first.
        /// </summary>
        public async IAsyncEnumerable<JournalEntryDTO> GetJournalRange(int cmdrId, IEnumerable<JournalTypeEnum> types, DateTime from, DateTime before, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            await using var context = _contextFactory.CreateDbContext();
            await context.Database.OpenConnectionAsync(ct);

            foreach (var typeId in types.Select(x => (int)x).Distinct())
            {
                await using var command = context.Database.GetDbConnection().CreateCommand();
                command.CommandText = "SELECT Filename, Offset, TimeStamp, EventData FROM \"JournalEntries\" INDEXED BY \"IX_JournalEntries_CommanderID_EventTypeId_TimeStamp\" "
                    + "WHERE CommanderID = @cmdr AND EventTypeId = @type AND TimeStamp >= @from AND TimeStamp < @before ORDER BY TimeStamp";
                command.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("@cmdr", cmdrId));
                command.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("@type", typeId));
                command.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("@from", from));
                command.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("@before", before));

                await using var reader = await command.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    yield return new JournalEntryDTO(reader.GetString(0), reader.GetInt64(1), reader.GetDateTime(2), cmdrId, typeId, reader.GetString(3));
                }
            }
        }

        /// <summary>
        /// Reads every event of the types, one type after another and oldest first within each.
        /// Can stop after a number of characters of the largest ones, which saves most of the reading.
        /// </summary>
        /// <param name="types">With how many characters to read. Zero is all of them.</param>
        public async IAsyncEnumerable<JournalEntryDTO> GetJournalStarts(int cmdrId, IReadOnlyDictionary<JournalTypeEnum, int> types, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            await using var context = _contextFactory.CreateDbContext();
            await context.Database.OpenConnectionAsync(ct);

            foreach (var (type, length) in types)
            {
                await using var command = context.Database.GetDbConnection().CreateCommand();
                command.CommandText = $"SELECT Filename, Offset, TimeStamp, {(length > 0 ? $"substr(EventData, 1, {length})" : "EventData")} FROM \"JournalEntries\" "
                    + "INDEXED BY \"IX_JournalEntries_CommanderID_EventTypeId_TimeStamp\" WHERE CommanderID = @cmdr AND EventTypeId = @type ORDER BY TimeStamp";
                command.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("@cmdr", cmdrId));
                command.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("@type", (int)type));

                await using var reader = await command.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    yield return new JournalEntryDTO(reader.GetString(0), reader.GetInt64(1), reader.GetDateTime(2), cmdrId, (int)type, reader.GetString(3));
                }
            }
        }

        /// <summary>Every event of a type, oldest first. For types without many.</summary>
        public List<string> GetEventData(int cmdrId, JournalTypeEnum type)
        {
            using var context = _contextFactory.CreateDbContext();

            return [.. context.JournalEntries
                .AsNoTracking()
                .Where(x => x.CommanderID == cmdrId && x.EventTypeId == (int)type)
                .OrderBy(x => x.TimeStamp)
                .Select(x => x.EventData)];
        }

        /// <summary>The newest event of a type, or null if there are none.</summary>
        public JournalEntryDTO? GetLatestEvent(int cmdrId, JournalTypeEnum type)
        {
            using var context = _contextFactory.CreateDbContext();

            return context.JournalEntries
                .AsNoTracking()
                .Where(x => x.CommanderID == cmdrId && x.EventTypeId == (int)type)
                .OrderByDescending(x => x.TimeStamp)
                .FirstOrDefault();
        }

        /// <summary>The file with the commander's newest event, or null if there are none.</summary>
        public string? GetLatestFilename(int cmdrId)
        {
            using var context = _contextFactory.CreateDbContext();

            return context.JournalEntries
                .AsNoTracking()
                .Where(x => x.CommanderID == cmdrId)
                .OrderByDescending(x => x.TimeStamp)
                .Select(x => x.Filename)
                .FirstOrDefault();
        }

        /// <summary>The saved events of every file starting with this, in order.</summary>
        public List<string> GetFileEvents(int cmdrId, string prefix)
        {
            using var context = _contextFactory.CreateDbContext();

            return [.. context.JournalEntries
                .AsNoTracking()
                .Where(x => x.Filename.CompareTo(prefix) >= 0 && x.Filename.CompareTo(prefix + "~") < 0 && x.CommanderID == cmdrId)
                .OrderBy(x => x.Filename)
                .ThenBy(x => x.Offset)
                .Select(x => x.EventData)];
        }

        // Leaves off which part of the session it is, such as 01.log
        private const string SessionColumn = "substr(j.Filename, 1, length(j.Filename) - 6)";

        /// <summary>Every time the commander entered the game, oldest first, with when their session ended.</summary>
        public List<SessionLogin> GetLogins(int cmdrId)
        {
            using var context = _contextFactory.CreateDbContext();
            context.Database.OpenConnection();
            using var command = context.Database.GetDbConnection().CreateCommand();
            // The plus keeps it from looking through everything the commander has done, rather than the end of the file
            command.CommandText = $"SELECT {SessionColumn}, j.TimeStamp, j.EventData, (SELECT e.TimeStamp FROM \"JournalEntries\" e WHERE e.Filename >= {SessionColumn} AND e.Filename < {SessionColumn} || '~' "
                + "AND +e.CommanderID = j.CommanderID ORDER BY e.Filename DESC, e.Offset DESC LIMIT 1) "
                + "FROM \"JournalEntries\" j INDEXED BY \"IX_JournalEntries_CommanderID_EventTypeId_TimeStamp\" WHERE j.CommanderID = @cmdr AND j.EventTypeId = @type ORDER BY j.TimeStamp";
            command.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("@cmdr", cmdrId));
            command.Parameters.Add(new Microsoft.Data.Sqlite.SqliteParameter("@type", (int)JournalTypeEnum.LoadGame));

            var logins = new List<SessionLogin>();
            using var reader = command.ExecuteReader();
            while (reader.Read())
                logins.Add(new(reader.GetString(0), DateTime.SpecifyKind(reader.GetDateTime(1), DateTimeKind.Utc), DateTime.SpecifyKind(reader.GetDateTime(3), DateTimeKind.Utc), reader.GetString(2)));
            return logins;
        }

        /// <summary>How many events of each type the commander has after a time.</summary>
        public Dictionary<JournalTypeEnum, int> GetEventCounts(int cmdrId, DateTime afterUtc)
        {
            using var context = _contextFactory.CreateDbContext();
            // Naming every type lets it count from the index, without reading the events
            var types = Enum.GetValues<JournalTypeEnum>().Select(x => (int)x).Distinct().ToList();

            return context.JournalEntries
                .AsNoTracking()
                .Where(x => x.CommanderID == cmdrId && types.Contains(x.EventTypeId) && x.TimeStamp > afterUtc)
                .GroupBy(x => x.EventTypeId)
                .Select(x => new { Type = x.Key, Count = x.Count() })
                .ToDictionary(x => (JournalTypeEnum)x.Type, x => x.Count);
        }

        /// <summary>When the commander last had an event of this type, or null if never.</summary>
        public DateTime? GetLatestEventTime(int cmdrId, JournalTypeEnum type)
        {
            using var context = _contextFactory.CreateDbContext();

            return context.JournalEntries
                .AsNoTracking()
                .Where(x => x.CommanderID == cmdrId && x.EventTypeId == (int)type)
                .Max(x => (DateTime?)x.TimeStamp);
        }

        /// <summary>When the commander last had an event of this type by a time, or null if never.</summary>
        public DateTime? GetLatestEventTime(int cmdrId, JournalTypeEnum type, DateTime untilUtc)
        {
            using var context = _contextFactory.CreateDbContext();

            return context.JournalEntries
                .AsNoTracking()
                .Where(x => x.CommanderID == cmdrId && x.EventTypeId == (int)type && x.TimeStamp <= untilUtc)
                .Max(x => (DateTime?)x.TimeStamp);
        }

        [GeneratedRegex("\"ShipID\":\\s*(\\d+)")]
        private static partial Regex ShipIdRegex();

        /// <summary>The commander's loadouts for these ships. Read as they are asked for, so stop once each has been found.</summary>
        public IEnumerable<(string Filename, long Offset, DateTime TimeStamp, JObject Raw)> GetLoadoutsNewestFirst(int cmdrId, IReadOnlySet<long> shipIds)
        {
            using var context = _contextFactory.CreateDbContext();

            var loadouts = context.JournalEntries
                .AsNoTracking()
                .Where(x => x.CommanderID == cmdrId && x.EventTypeId == (int)JournalTypeEnum.Loadout)
                .OrderByDescending(x => x.TimeStamp)
                .ThenByDescending(x => x.Offset)
                .AsEnumerable();

            foreach (var entry in loadouts)
            {
                // There can be tens of thousands and they are long, so only those needed are parsed
                if (ShipIdRegex().Match(entry.EventData) is { Success: true } match
                    && long.TryParse(match.Groups[1].Value, out var id) && shipIds.Contains(id))
                {
                    yield return (entry.Filename, entry.Offset, entry.TimeStamp, JObject.Parse(entry.EventData));
                }
            }
        }

        /// <summary>Events of these types from a time up to an entry in a journal, oldest first.</summary>
        public List<JObject> GetEventsBefore(int cmdrId, List<JournalTypeEnum> types, DateTime fromUtc, DateTime untilUtc, string filename, long offset)
        {
            var typeIds = types.Select(x => (int)x).ToList();
            using var context = _contextFactory.CreateDbContext();

            return [.. context.JournalEntries
                .AsNoTracking()
                .Where(x => x.CommanderID == cmdrId && typeIds.Contains(x.EventTypeId) && x.TimeStamp >= fromUtc && x.TimeStamp <= untilUtc)
                .OrderBy(x => x.TimeStamp)
                .ThenBy(x => x.Offset)
                .AsEnumerable()
                .Where(x => x.Filename != filename || x.Offset < offset)
                .Select(x => JObject.Parse(x.EventData))];
        }

        public async Task<List<JournalEntry>> GetJournalEntriesOfType(int cmdrId, List<JournalTypeEnum> types)
        {
            return await GetJournalEntriesOfType(cmdrId, types, DateTime.MinValue);
        }

        public async Task GetJournalsStream(int cmdrId, IEnumerable<JournalTypeEnum> types, DateTime age, Func<JournalEntry, Task> callBack, IProgress<int>? progress)
        {
            var typeIds = types.Select(t => (int)t).Distinct().ToList();
            if (typeIds.Count == 0)
                return;

            var minDate = new DateTime(age.Year, age.Month, age.Day, 0, 0, 0, DateTimeKind.Utc);

            await using var context = _contextFactory.CreateDbContext();

            //Base filtered query (hits Index #2: CommanderID, EventTypeId, TimeStamp)
            var baseQuery = context.JournalEntries
                .AsNoTracking()
                .Where(x => x.CommanderID == cmdrId
                         && typeIds.Contains(x.EventTypeId)
                         && x.TimeStamp >= minDate);

            //Index-only count (skips ORDER BY and skips reading EventData blobs)
            int total = await baseQuery.CountAsync();
            if (total == 0)
                return;

            //Project only the 5 columns needed (skips parsing TimeStamp column on every row)
            var orderedQuery = baseQuery
                .OrderBy(x => x.TimeStamp)
                .ThenBy(x => x.Offset)
                .Select(x => new
                {
                    x.Filename,
                    x.Offset,
                    x.CommanderID,
                    x.EventTypeId,
                    x.EventData
                });

            int processedCount = 0;
            int lastReportedPercent = -1;
            double invTotal = 100.0 / total;
            int failed = 0;

            await foreach (var x in orderedQuery.AsAsyncEnumerable())
            {
                JournalEntry entry;
                processedCount++;
                try
                {
                    var eventData = JournalWatcher.GetEventData(x.EventData);
                    if (eventData is null)
                    {
                        appLog.Warn("Journal Database", $"Skipping {(JournalTypeEnum)x.EventTypeId}: no event data ({x.Filename} @ offset {x.Offset})");
                        continue;
                    }

                    entry = new JournalEntry(
                        x.Filename,
                        x.Offset,
                        x.CommanderID,
                        (JournalTypeEnum)x.EventTypeId,
                        eventData,
                        eventData.OriginalEvent);
                }
                catch (Exception ex)
                {
                    if (++failed <= 5)
                        appLog.Error("Journal Database", $"Failed to rebuild ... ({x.Filename} @ offset {x.Offset})", ex);
                    continue;
                }

                var task = callBack(entry);
                if (!task.IsCompletedSuccessfully)
                    await task;
    
                int currentPercent = (int)(processedCount * invTotal);

                if (currentPercent > lastReportedPercent)
                {
                    lastReportedPercent = currentPercent;
                    progress?.Report(currentPercent);
                }
            }

            if (failed > 5)
                appLog.Warn("Journal Database", $"{failed:N0} journal entries failed to rebuild in total (first 5 logged)");
        }

        public async Task<List<JournalEntry>> GetJournalEntriesOfType(int cmdrId, List<JournalTypeEnum> types, DateTime age)
        {
            if (types.Contains(JournalTypeEnum.Fileheader) == false)
                types.Add(JournalTypeEnum.Fileheader);

            using var context = _contextFactory.CreateDbContext();

            var ret = await context.JournalEntries
                .Where(x => x.CommanderID == cmdrId
                            && x.TimeStamp.Date >= age.Date
                            && types.Contains((JournalTypeEnum)x.EventTypeId))
                .OrderBy(x => x.TimeStamp)
                .ThenBy(x => x.Offset)
                .Select(x => new JournalEntry(
                    x.Filename,
                    x.Offset,
                    x.CommanderID,
                    (JournalTypeEnum)x.EventTypeId,
                    JournalWatcher.GetEventData(x.EventData),
                    null))
                .ToListAsync();

            var firstHeader = ret.FirstOrDefault(x => x.EventType == JournalTypeEnum.Fileheader);

            if (firstHeader != null)
            {
                var index = ret.IndexOf(firstHeader);

                if (index > 0)
                {
                    ret.RemoveRange(0, index);
                }
            }
            return ret;
        }

        public Task ParseJournalEventsOfType(int cmdrId, List<JournalTypeEnum> types, Action<JournalEntry> callback, DateTime age)
        {
            using var context = _contextFactory.CreateDbContext();

            var entries = context.JournalEntries
                .Where(x => x.TimeStamp >= age && cmdrId == x.CommanderID)
                .EventTypeCompare(types)
                .OrderBy(x => x.TimeStamp)
                .ThenBy(x => x.Offset);

            foreach (var e in entries)
            {
                callback.Invoke(new JournalEntry(
                    e.Filename,
                    e.Offset,
                    e.CommanderID,
                    (JournalTypeEnum)e.EventTypeId,
                    JournalWatcher.GetEventData(e.EventData),
                    null));
            }
            return Task.CompletedTask;
        }

        /// <summary>Steps through the primary key, as DISTINCT reads every row</summary>
        public const string JournalFilenamesSql = """
            WITH RECURSIVE names(name) AS (
                SELECT MIN(Filename) FROM JournalEntries
                UNION ALL
                SELECT (SELECT MIN(Filename) FROM JournalEntries WHERE Filename > name) FROM names WHERE name IS NOT NULL
            )
            SELECT name AS Value FROM names WHERE name IS NOT NULL
            """;

        /// <summary>Every journal that anything has been saved from</summary>
        public async Task<HashSet<string>> GetJournalFilenames()
        {
            using var context = _contextFactory.CreateDbContext();
            return new(await context.Database.SqlQueryRaw<string>(JournalFilenamesSql).ToListAsync(), StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>When the last thing in a commander's journals happened</summary>
        public async Task<DateTime?> GetNewestEntryTime(int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();
            return await context.JournalEntries.Where(x => x.CommanderID == commanderId).MaxAsync(x => (DateTime?)x.TimeStamp);
        }

        public HashSet<string> GetAllReadFilenames()
        {
            var fourWeeks = DateTime.UtcNow.AddDays(-28);
            using var context = _contextFactory.CreateDbContext();

            return [.. context.JournalEntries
                .AsNoTracking()
                .Where(x => (x.EventTypeId == (int)JournalTypeEnum.Shutdown && x.TimeStamp >= fourWeeks)
                         || (x.EventTypeId == (int)JournalTypeEnum.Fileheader && x.TimeStamp < fourWeeks))
                .Select(x => x.Filename)
                .Distinct()];
        }
        #endregion

        #region Settings
        public List<SettingsDTO> GetAllSettings()
        {
            using var context = _contextFactory.CreateDbContext();

            return [.. context.Settings];
        }

        public void AddSettings(List<SettingsDTO> settings)
        {
            if (settings.Count == 0)
                return;

            using var context = _contextFactory.CreateDbContext();

            var existing = context.Settings.ToDictionary(x => x.Id);

            foreach (var item in settings)
            {
                if (existing.TryGetValue(item.Id, out var tracked))
                {
                    context.Entry(tracked).CurrentValues.SetValues(item);
                }
                else
                {
                    context.Settings.Add(item);
                    existing[item.Id] = item;
                }
            }

            context.SaveChanges();
        }

        public void AddSetting(SettingsDTO settings)
        {
            using var context = _contextFactory.CreateDbContext();

            context.Settings.
                Upsert(settings)
                .On(x => x.Id)
                .Run();

            context.SaveChanges();
        }
        #endregion       

        #region Colonisation
        public List<ColonisationRouteSystem> GetColonisationRoute(int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            var systems = context.ColonisationRouteSystems
                .Where(x => x.CommanderId == commanderId)
                .OrderBy(x => x.HopNumber)
                .Select(x => new ColonisationRouteSystem(x));
            return [.. systems];
        }

        public void SaveColonitationRoute(List<ColonisationRouteSystem> systems, int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            var commanderSystems = context.ColonisationRouteSystems.Where(x => x.CommanderId == commanderId);

            foreach (var system in commanderSystems)
            {
                context.ColonisationRouteSystems.Remove(system);
            }
            //-1 is the designation for a target system
            //0 is the start system
            var startAndEndSystems = systems.Where(x => x.HopNumber < 0);

            context.ColonisationRouteSystems.AddRange(startAndEndSystems.Select(x => new ColonisationRouteSystemDTO(
                    commanderId,
                    x.SystemAddress,
                    x.HopNumber,
                    x.SystemName,
                    x.Position.X,
                    x.Position.Y,
                    x.Position.Z,
                    x.StarClass,
                    x.Built,
                    x.Hub,
                    x.Notes,
                    x.BodyCount,
                    x.StarCount)));

            var routeSystems = systems.Where(x => x.HopNumber >= 0).ToList();
            var count = routeSystems.Count;

            for (var i = 0; i < count; i++)
            {
                var system = routeSystems[i];

                var newSystem = new ColonisationRouteSystemDTO(
                    commanderId,
                    system.SystemAddress,
                    i + 1,
                    system.SystemName,
                    system.Position.X,
                    system.Position.Y,
                    system.Position.Z,
                    system.StarClass,
                    system.Built,
                    system.Hub,
                    system.Notes,
                    system.BodyCount,
                    system.StarCount);

                context.ColonisationRouteSystems.Add(newSystem);
            }

            context.SaveChanges();
        }

        public List<WatchedMarket> GetWatchedMarkets(int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            return [.. context.WatchedMarkets.Where(x => x.CommanderID == commanderId).Select(x => new WatchedMarket(x))];
        }

        public void RemoveWatchedMarket(WatchedMarket market, int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            var watchedMarket = context.WatchedMarkets.FirstOrDefault(x => x.CommanderID == commanderId && x.MarketID == market.MarketID);

            if (watchedMarket == null)
                return;

            context.WatchedMarkets.Remove(watchedMarket);

            context.SaveChanges();
        }

        public void AddWatchedMarket(WatchedMarket market, int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            context.WatchedMarkets
                .Upsert(new WatchedMarketDTO(market.Name, market.MarketID, Json.SerialiseJsonToString(market.ItemsForPurchase), commanderId))
                .On(dto => new { dto.CommanderID, dto.MarketID })
                .Run();

            context.SaveChanges();
        }

        public void SaveWatchedMarkets(List<WatchedMarket> markets, int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            var dtos = markets.Select(market => new WatchedMarketDTO(market.Name, market.MarketID, Json.SerialiseJsonToString(market.ItemsForPurchase), commanderId));

            context.WatchedMarkets
                .UpsertRange(dtos)
                .On(dto => new { dto.CommanderID, dto.MarketID })
                .Run();

            context.SaveChanges();

            //using var context = _contextFactory.CreateDbContext();

            //foreach (var market in context.WatchedMarkets.Where(x => x.CommanderID == commanderId || x.CommanderID <= 0))
            //{
            //    context.WatchedMarkets.Remove(market);
            //}

            //if (markets.Count > 0)
            //{
            //    foreach (var market in markets)
            //    {
            //        context.WatchedMarkets.Add(new WatchedMarketDTO(market.LocalName, market.MarketID, Json.SerialiseJsonToString(market.ItemsForPurchase), commanderId));
            //    }
            //}
            //context.SaveChanges();
        }

        public HashSet<Tuple<ulong, ulong>> GetInactiveDepots()
        {
            using var context = _contextFactory.CreateDbContext();

            return [.. context.InactiveDepots.Select(x => Tuple.Create(x.MarketID, x.SystemAddress))];
        }

        public void AddInactiveDepot(ulong marketID, ulong systemAddress, string stationName)
        {
            using var context = _contextFactory.CreateDbContext();
            context.InactiveDepots.
                Upsert(new DTOs.InactiveDepotsDTO(marketID, systemAddress, stationName))
                .Run();

            context.SaveChanges();
        }

        public void RemoveInactiveDepot(ulong marketID, ulong systemAddress)
        {
            using var context = _contextFactory.CreateDbContext();

            //The station name can change after the depot was set inactive so is not checked
            var knownDepots = context.InactiveDepots.Where(x => x.MarketID == marketID && x.SystemAddress == systemAddress).ToList();

            if (knownDepots.Count > 0)
            {
                context.InactiveDepots.RemoveRange(knownDepots);
                context.SaveChanges();
            }
        }

        public HashSet<Tuple<ulong, ulong>> GetDepotShoppingList()
        {
            using var context = _contextFactory.CreateDbContext();

            return [.. context.DepotShoppingList.Select(x => Tuple.Create(x.MarketID, x.SystemAddress))];
        }

        public void AddShoppingListDepot(ulong marketID, ulong systemAddress, string stationName)
        {
            using var context = _contextFactory.CreateDbContext();
            context.DepotShoppingList.
                Upsert(new DTOs.DepotShoppingListDTO(marketID, systemAddress, stationName))
                .Run();

            context.SaveChanges();
        }

        public void RemoveShoppingListDepot(ulong marketID, ulong systemAddress)
        {
            using var context = _contextFactory.CreateDbContext();

            var knownDepot = context.DepotShoppingList.FirstOrDefault(x => x.MarketID == marketID && x.SystemAddress == systemAddress);

            if (knownDepot != null)
            {
                context.DepotShoppingList.Remove(knownDepot);
                context.SaveChanges();
            }
        }

        public Dictionary<ColonisationBuild, int> GetColonisationWishList(int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            return context.ColonisationWishList.Where(x => x.CommanderID == commanderId).ToDictionary(x => x.Build, x => x.Count);
        }

        public void UpdateColonisationWishList(int commanderId, Dictionary<ColonisationBuild, int> dict)
        {
            using var context = _contextFactory.CreateDbContext();

            context.ColonisationWishList.Where(x => x.CommanderID == commanderId).ExecuteDelete();

            context.ColonisationWishList.AddRange(dict.Select(x => new ColonisationBuildWishlistItemDTO() { CommanderID = commanderId, Build = x.Key, Count = x.Value }));

            context.SaveChanges();
        }
        #endregion

        #region Colony plans
        public ColonyPlan? GetColonyPlan(int commanderId, ulong systemAddress)
        {
            using var context = _contextFactory.CreateDbContext();

            var json = context.ColonyPlans.Where(x => x.CommanderID == commanderId && x.SystemAddress == systemAddress)
                                          .Select(x => x.Json)
                                          .FirstOrDefault();

            return json is null ? null : JsonConvert.DeserializeObject<ColonyPlan>(json);
        }

        public List<RouteBucketSystemDTO> GetRouteBucket(int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            return [.. context.RouteBucketSystems.AsNoTracking().Where(x => x.CommanderID == commanderId)];
        }

        /// <summary>Replaces everything that was in it.</summary>
        public void SaveRouteBucket(int commanderId, IReadOnlyCollection<RouteBucketSystemDTO> systems)
        {
            using var context = _contextFactory.CreateDbContext();
            using var transaction = context.Database.BeginTransaction();

            context.RouteBucketSystems.Where(x => x.CommanderID == commanderId).ExecuteDelete();
            context.RouteBucketSystems.AddRange(systems);
            context.SaveChanges();
            transaction.Commit();
        }

        public List<MarkedOrganicDTO> GetMarkedOrganics(int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            return [.. context.MarkedOrganics.AsNoTracking().Where(x => x.CommanderID == commanderId)];
        }

        public void UpdateMarkedOrganics(IReadOnlyCollection<MarkedOrganicDTO> added, IReadOnlyCollection<MarkedOrganicDTO> removed)
        {
            using var context = _contextFactory.CreateDbContext();

            context.MarkedOrganics.AddRange(added);
            context.MarkedOrganics.RemoveRange(removed);
            context.SaveChanges();
        }

        public List<RigMapDTO> GetRigMaps()
        {
            using var context = _contextFactory.CreateDbContext();

            return [.. context.RigMaps.AsNoTracking()];
        }

        /// <returns>The ID it was given.</returns>
        public int AddRigMap(string text)
        {
            using var context = _contextFactory.CreateDbContext();

            var map = new RigMapDTO { Text = text };
            context.RigMaps.Add(map);
            context.SaveChanges();
            return map.Id;
        }

        public void DeleteRigMap(int id)
        {
            using var context = _contextFactory.CreateDbContext();

            context.RigMaps.Where(x => x.Id == id).ExecuteDelete();
        }

        /// <summary>The systems the commander has a plan for.</summary>
        public Dictionary<ulong, string> GetColonyPlanSystems(int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            return context.ColonyPlans.Where(x => x.CommanderID == commanderId).ToDictionary(x => x.SystemAddress, x => x.SystemName);
        }

        /// <summary>An empty plan is removed.</summary>
        public void SaveColonyPlan(int commanderId, ColonyPlan plan)
        {
            using var context = _contextFactory.CreateDbContext();

            var known = context.ColonyPlans.FirstOrDefault(x => x.CommanderID == commanderId && x.SystemAddress == plan.SystemAddress);

            if (plan.IsEmpty)
            {
                if (known is null)
                    return;
                context.ColonyPlans.Remove(known);
                context.SaveChanges();
                return;
            }

            if (known is null)
            {
                known = new() { CommanderID = commanderId, SystemAddress = plan.SystemAddress };
                context.ColonyPlans.Add(known);
            }
            known.SystemName = plan.SystemName;
            known.Json = JsonConvert.SerializeObject(plan);
            context.SaveChanges();
        }

        /// <summary>The factions in a system each time any commander arrived there. Legacy ones are left out, as that galaxy has its own</summary>
        public async Task<List<FactionVisit>> GetFactionVisits(ulong systemAddress, CancellationToken token)
        {
            const int location = (int)JournalTypeEnum.Location;
            const int jump = (int)JournalTypeEnum.FSDJump;
            const int carrierJump = (int)JournalTypeEnum.CarrierJump;

            var address = $"%\"SystemAddress\":{systemAddress},%";

            await using var context = _contextFactory.CreateDbContext();
            var commanders = (await context.JournalCommanders.AsNoTracking().Select(x => new { x.Id, x.Name }).ToListAsync(token))
                                .Where(x => x.Name.EndsWith("(Legacy)") == false)
                                .Select(x => x.Id)
                                .ToHashSet();
            var entries = await context.JournalEntries.AsNoTracking()
                                                      .Where(x => (x.EventTypeId == location || x.EventTypeId == jump || x.EventTypeId == carrierJump) && EF.Functions.Like(x.EventData, address))
                                                      .Select(x => new { x.CommanderID, x.TimeStamp, x.EventData })
                                                      .ToListAsync(token);

            var ret = new List<FactionVisit>();
            foreach (var entry in entries.Where(x => commanders.Contains(x.CommanderID)))
            {
                token.ThrowIfCancellationRequested();
                if (JObject.Parse(entry.EventData)["Factions"]?.ToObject<List<Faction>>() is { Count: > 0 } factions)
                    ret.Add(factions.ToVisit(entry.TimeStamp));
            }
            return ret;
        }

        /// <summary>
        /// Everything in the journals of every commander about what is built in a system, for each of them in order.
        /// Depots don't say which system they are in, so that comes from the last docking before.
        /// </summary>
        public async Task<List<List<JObject>>> GetColonyEvents(ulong systemAddress)
        {
            const int docked = (int)JournalTypeEnum.Docked;
            const int depot = (int)JournalTypeEnum.ColonisationConstructionDepot;

            var address = $"%\"SystemAddress\":{systemAddress},%";
            var ret = new List<List<JObject>>();

            await using var context = _contextFactory.CreateDbContext();
            var entries = context.JournalEntries.AsNoTracking();

            foreach (var commander in await context.JournalCommanders.Select(x => x.Id).ToListAsync())
            {
                var found = await entries.Where(x => x.CommanderID == commander && x.EventTypeId == docked && EF.Functions.Like(x.EventData, address))
                                         .Select(x => new { x.TimeStamp, x.Offset, x.EventData })
                                         .ToListAsync();
                // Merged when they are stored. Most are in systems where nothing was ever docked at
                var signals = await entries.Where(x => x.CommanderID == commander && x.EventTypeId == (int)JournalTypeEnum.FSSSignalsDiscovered && EF.Functions.Like(x.EventData, address))
                                           .Select(x => new { x.TimeStamp, x.Offset, x.EventData })
                                           .ToListAsync();
                if (found.Count == 0 && signals.Count == 0)
                    continue;

                var approaches = await entries.Where(x => x.CommanderID == commander && x.EventTypeId == (int)JournalTypeEnum.ApproachSettlement && EF.Functions.Like(x.EventData, address))
                                              .Select(x => new { x.TimeStamp, x.Offset, x.EventData })
                                              .ToListAsync();
                var depots = await entries.Where(x => x.CommanderID == commander && x.EventTypeId == depot)
                                          .Select(x => new { x.TimeStamp, x.Offset, x.EventData })
                                          .ToListAsync();
                var dockings = await entries.Where(x => x.CommanderID == commander && x.EventTypeId == docked)
                                            .OrderBy(x => x.TimeStamp)
                                            .Select(x => x.TimeStamp)
                                            .ToListAsync();

                var here = found.Select(x => x.TimeStamp).ToHashSet();
                foreach (var item in depots)
                {
                    var index = dockings.BinarySearch(item.TimeStamp);
                    if (index < 0)
                        index = ~index - 1;
                    if (index >= 0 && here.Contains(dockings[index]))
                        found.Add(item);
                }

                ret.Add([.. found.Concat(approaches).Concat(signals).OrderBy(x => x.TimeStamp).ThenBy(x => x.Offset).Select(x => JObject.Parse(x.EventData))]);
            }
            return ret;
        }

        /// <summary>
        /// The same for many systems at once, which reads the journals only one time.
        /// </summary>
        public async Task<Dictionary<ulong, List<List<JObject>>>> GetColonyEvents(IReadOnlyCollection<ulong> systemAddresses)
        {
            const int docked = (int)JournalTypeEnum.Docked;
            const int depot = (int)JournalTypeEnum.ColonisationConstructionDepot;

            var ret = new Dictionary<ulong, List<List<JObject>>>();
            if (systemAddresses.Count == 0)
                return ret;

            // Taken from the text, as SQLite's JSON functions fail on anything that isn't valid. The numbers are safe to put in the query
            var sql = $"""
                SELECT * FROM JournalEntries
                WHERE EventTypeId IN ({docked}, {(int)JournalTypeEnum.FSSSignalsDiscovered}, {(int)JournalTypeEnum.ApproachSettlement})
                  AND CAST(substr(EventData, instr(EventData, '"SystemAddress":') + 16, 21) AS INTEGER) IN ({string.Join(',', systemAddresses)})
                UNION ALL
                SELECT * FROM JournalEntries WHERE EventTypeId = {depot}
                """;

            await using var context = _contextFactory.CreateDbContext();
            var entries = await context.JournalEntries.FromSqlRaw(sql)
                                                      .AsNoTracking()
                                                      .Select(x => new { x.CommanderID, x.TimeStamp, x.Offset, x.EventTypeId, x.EventData })
                                                      .ToListAsync();

            foreach (var commander in entries.GroupBy(x => x.CommanderID).OrderBy(x => x.Key))
            {
                var systems = new Dictionary<ulong, List<JObject>>();
                // Where a market was last docked at, as depots don't say which system they are in
                var markets = new Dictionary<ulong, ulong>();
                foreach (var entry in commander.OrderBy(x => x.TimeStamp).ThenBy(x => x.Offset))
                {
                    var evt = JObject.Parse(entry.EventData);
                    ulong system;
                    if (entry.EventTypeId == depot)
                    {
                        if (!markets.TryGetValue(evt.Value<ulong>("MarketID"), out system))
                            continue;
                    }
                    else
                    {
                        system = evt.Value<ulong>("SystemAddress");
                        if (entry.EventTypeId == docked)
                            markets[evt.Value<ulong>("MarketID")] = system;
                    }

                    if (!systems.TryGetValue(system, out var events))
                        systems.Add(system, events = []);
                    events.Add(evt);
                }

                foreach (var (system, events) in systems)
                {
                    if (!ret.TryGetValue(system, out var commanders))
                        ret.Add(system, commanders = []);
                    commanders.Add(events);
                }
            }
            return ret;
        }

        public List<ColonyPlan> GetColonyPlans(int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            return [.. context.ColonyPlans.Where(x => x.CommanderID == commanderId)
                                          .Select(x => x.Json)
                                          .AsEnumerable()
                                          .Select(x => JsonConvert.DeserializeObject<ColonyPlan>(x))
                                          .OfType<ColonyPlan>()];
        }
        #endregion

        #region TickData
        public async Task<bool> TryAddTick(BGSTickData data)
        {
            using var context = _contextFactory.CreateDbContext();

            var known = await context.TickData.FirstOrDefaultAsync(x => string.Equals(x.Id, data.Id));

            if (known != null)
            {
                return false;
            }

            context.TickData.Add(data);
            await context.SaveChangesAsync();
            return true;
        }

        public async Task AddTickData(IEnumerable<BGSTickData> data)
        {
            using var context = _contextFactory.CreateDbContext();
            context.TickData.
                UpsertRange(data)
                .Run();

            await context.SaveChangesAsync();
        }

        public async Task<List<BGSTickData>> GetTickData(DateTime maxAge)
        {
            using var context = _contextFactory.CreateDbContext();

            return await context.TickData.Where(x => x.Time >= maxAge && x.Hidden == false)
                                         .OrderByDescending(x => x.Time)
                                         .ToListAsync();
        }

        internal async Task DeleteTickData(string iD)
        {
            using var context = _contextFactory.CreateDbContext();

            var data = context.TickData.FirstOrDefault(x => string.Equals(iD, x.Id));

            if (data is null)
                return;

            if (data.ManualTick == false)
            {
                data.Hidden = true;
                await context.SaveChangesAsync();
                return;
            }

            context.TickData.Remove(data);
            await context.SaveChangesAsync();
        }
        #endregion

        #region Bounties
        public Dictionary<string, DateTime> GetIgnoredBounties(int commanderID)
        {
            using var context = _contextFactory.CreateDbContext();

            return context.IgnoredBounties.Where(x => x.CommanderID == commanderID).ToDictionary(x => x.FactionName, x => x.BeforeDate);
        }

        public void DeleteIgnoredBounty(int commanderID, string factionName)
        {
            using var context = _contextFactory.CreateDbContext();

            var data = context.IgnoredBounties.FirstOrDefault(x => x.CommanderID == commanderID && string.Equals(x.FactionName, factionName));

            if (data is null)
                return;

            context.IgnoredBounties.Remove(data);
            context.SaveChanges();
        }

        public void AddIgnoredBounty(int commanderID, string factionName, DateTime beforeDate)
        {
            using var context = _contextFactory.CreateDbContext();

            var known = context.IgnoredBounties.FirstOrDefault(x => x.CommanderID == commanderID && string.Equals(x.FactionName, factionName));

            if (known == null)
            {
                known = new DTOs.IgnoredBounties(commanderID, factionName, beforeDate);
                context.IgnoredBounties.Add(known);
            }

            known.BeforeDate = beforeDate;
            context.SaveChanges();
        }
        #endregion

        #region Compass Bookmarks
        /// <param name="deletedSystems">Addresses of the systems to remove, along with their bookmarks.</param>
        public async Task SaveBookmarks(IEnumerable<SystemBookmarkVM> systemBookmarks, IReadOnlyCollection<ulong> deletedSystems)
        {
            using var context = _contextFactory.CreateDbContext();

            foreach (var address in deletedSystems)
            {
                if (context.SystemBookmarks.Include(x => x.Bookmarks).FirstOrDefault(x => x.Address == address) is { } deleted)
                    context.SystemBookmarks.Remove(deleted);
            }

            foreach (var system in systemBookmarks)
            {
                var knownSystem = context.SystemBookmarks.Include(x => x.Bookmarks).FirstOrDefault(x => x.Address == system.Address);

                if (knownSystem == null)
                {
                    knownSystem = new SystemBookmarkDTO()
                    {
                        Address = system.Address,
                        Name = system.Name,
                        X = system.X,
                        Y = system.Y,
                        Z = system.Z,
                        Bookmarks = []
                    };
                    context.SystemBookmarks.Add(knownSystem);
                }

                knownSystem.Notes = system.Notes;
                //Clear the bookmarks in the database and create new ones in case some have been deleted in the ui
                knownSystem.Bookmarks.Clear();
                foreach (var bookmark in system.Bookmarks)
                {
                    var mark = new BookMarkDTO()
                    {
                        BodyId = bookmark.BodyId,
                        BodyName = bookmark.BodyName,
                        BodyNameLocal = bookmark.BodyNameLocal,
                        BookmarkName = bookmark.BookmarkName,
                        Description = bookmark.Description,
                        Latitude = bookmark.Latitude,
                        Longitude = bookmark.Longitude,
                    };

                    knownSystem.Bookmarks.Add(mark);
                }
            }

            await context.SaveChangesAsync(true);
        }

        public async Task<List<SystemBookmark>> GetAllBookmarks()
        {
            using var context = _contextFactory.CreateDbContext();

            var ret = await context.SystemBookmarks
                .Include(body => body.Bookmarks)
                .Select(x => new SystemBookmark(x))
                .ToListAsync();

            return ret;
        }
        #endregion

        #region Spansh
        internal List<SpanshRouteContainer> GetSpanshRoutes(int commanderId)
        {
            using var context = _contextFactory.CreateDbContext();

            var ret = context.SpanshRoutes.Where(x => x.CommanderID == commanderId).Select(x => new SpanshRouteContainer(x));

            return [.. ret];
        }

        internal void DeleteSpanshRoute(SpanshRouteContainer container, int selectedCommanderID)
        {
            using var context = _contextFactory.CreateDbContext();

            var known = context.SpanshRoutes.Where(x => x.CommanderID == selectedCommanderID
                                            && x.CreatedDate == container.CreatedDate
                                            && x.Format == container.Format
                                            && x.RouteType == container.RouteType).FirstOrDefault();

            if (known != null)
            {
                context.SpanshRoutes.Remove(known);
                context.SaveChanges();
            }
        }

        internal void SaveSpanshRoutes(IEnumerable<SpanshRouteContainer> routes, int commanderId)
        {
            var dtos = routes.Select(x => x.GetDTO(commanderId));

            using var context = _contextFactory.CreateDbContext();

            context.SpanshRoutes.UpsertRange(dtos)
                .On(e => new { e.CommanderID, e.CreatedDate })
                .Run();

            context.SaveChanges();
        }

        private static readonly JsonSerializer Serializer = JsonSerializer.CreateDefault();

        private static byte[] CompressSpanshResults(List<SpanshSystemSearchResult> results)
        {
            using var output = new MemoryStream();
            using (var brotli = new BrotliStream(output, CompressionLevel.Fastest, leaveOpen: true))
            using (var streamWriter = new StreamWriter(brotli))
            using (var jsonWriter = new JsonTextWriter(streamWriter))
            {
                Serializer.Serialize(jsonWriter, results);
            }
            return output.ToArray();
        }

        private static List<SpanshSystemSearchResult> DecompressSpanshResults(byte[] compressed)
        {
            if (compressed.Length == 0)
                return [];

            using var input = new MemoryStream(compressed);
            using var brotli = new BrotliStream(input, CompressionMode.Decompress);
            using var streamReader = new StreamReader(brotli);
            using var jsonReader = new JsonTextReader(streamReader);
            return Serializer.Deserialize<List<SpanshSystemSearchResult>>(jsonReader) ?? [];
        }

        // Paste over the matching members in your database provider class.
        // Needs: System.IO.Compression, Newtonsoft.Json, Microsoft.EntityFrameworkCore (as in your existing code).

        // The database can hold far more rows than memory does: rows are cheap on disk, and only the newest
        // ones that fit the cache's entry and star budgets are restored at startup.
        private const int MaxStoredSpanshRows = 5000;

        public async Task RestoreSpanshBoxelCacheAsync(SpanshBoxelLruCache targetCache, CancellationToken ct = default)
        {
            await using var db = _contextFactory.CreateDbContext();

            // Newest first (the old code took the OLDEST rows once there were more than the limit),
            // stopping as soon as the cache's entry or star budget is reached. Rows stream, so unused blobs are never loaded.
            var restored = new List<(ulong BoxelId, List<SpanshSystemSearchResult> Results, bool IncludesNeighbours, DateTime CachedAtUtc)>();
            int stars = 0;

            var query = db.SpanshBoxelCache
                .AsNoTracking()
                .OrderByDescending(x => x.LastAccessedUtcTicks)
                .AsAsyncEnumerable();

            await foreach (var row in query.WithCancellation(ct))
            {
                if (restored.Count >= targetCache.MaxEntries)
                    break;

                var results = DecompressSpanshResults(row.CompressedSystems);

                // Always keep the most recent entry, even if it alone exceeds the star budget
                if (restored.Count > 0 && stars + results.Count > targetCache.MaxStars)
                    break;

                stars += results.Count;
                restored.Add((unchecked((ulong)row.BoxelId), results, row.IncludesNeighbours,
                              new DateTime(row.CachedAtUtcTicks, DateTimeKind.Utc)));
            }

            // Insert oldest first so the most recently used entry ends up at the front of the LRU list
            for (int i = restored.Count - 1; i >= 0; i--)
            {
                var e = restored[i];
                targetCache.Set(e.BoxelId, e.Results, e.IncludesNeighbours, e.CachedAtUtc);
            }
        }

        public async Task SaveSpanshBoxelCacheAsync(IReadOnlyList<(ulong BoxelId, List<SpanshSystemSearchResult> Results, bool IncludesNeighbours, DateTime CachedAtUtc)> entries, CancellationToken ct = default)
        {
            if (entries.Count == 0)
                return;

            var keys = entries.Select(e => unchecked((long)e.BoxelId)).ToList();

            await using var db = _contextFactory.CreateDbContext();

            var existingMap = await db.SpanshBoxelCache
                .Where(x => keys.Contains(x.BoxelId))
                .ToDictionaryAsync(x => x.BoxelId, ct);

            long baseTicks = DateTime.UtcNow.Ticks - entries.Count;

            for (int index = 0; index < entries.Count; index++)
            {
                var e = entries[index];
                long key = unchecked((long)e.BoxelId);
                long lastAccessed = baseTicks + index;
                long cachedAtTicks = e.CachedAtUtc.Ticks;

                if (existingMap.TryGetValue(key, out var existing))
                {
                    existing.LastAccessedUtcTicks = lastAccessed;

                    // Only re-serialise and compress when the data actually changed; most entries are unchanged on exit
                    if (existing.CachedAtUtcTicks != cachedAtTicks || existing.IncludesNeighbours != e.IncludesNeighbours)
                    {
                        existing.IncludesNeighbours = e.IncludesNeighbours;
                        existing.CachedAtUtcTicks = cachedAtTicks;
                        existing.CompressedSystems = CompressSpanshResults(e.Results);
                    }
                }
                else
                {
                    db.SpanshBoxelCache.Add(new SpanshBoxelCacheDTO
                    {
                        BoxelId = key,
                        IncludesNeighbours = e.IncludesNeighbours,
                        LastAccessedUtcTicks = lastAccessed,
                        CachedAtUtcTicks = cachedAtTicks,
                        CompressedSystems = CompressSpanshResults(e.Results)
                    });
                }
            }

            await db.SaveChangesAsync(ct);

            // Trim the oldest rows beyond the stored limit
            int totalCount = await db.SpanshBoxelCache.CountAsync(ct);
            if (totalCount > MaxStoredSpanshRows)
            {
                await db.SpanshBoxelCache
                    .OrderBy(x => x.LastAccessedUtcTicks)
                    .Take(totalCount - MaxStoredSpanshRows)
                    .ExecuteDeleteAsync(ct);
            }
        }
        #endregion

        #region BGS
        public List<BGSIgnoredSystems> GetBGSIgnoredSystems()
        {
            using var context = _contextFactory.CreateDbContext();

            var ret = context.BGSIgnoredSystems.Select(x => new BGSIgnoredSystems(x.SystemAddress, x.SystemName));

            return [.. ret];
        }

        public void SetIgnoredBGSSystems(List<BGSIgnoredSystems> systems)
        {
            using var context = _contextFactory.CreateDbContext();

            foreach (var ignored in context.BGSIgnoredSystems)
            {
                context.BGSIgnoredSystems.Remove(ignored);
            }

            if (systems.Count > 0)
            {
                foreach (var system in systems)
                {
                    context.BGSIgnoredSystems.Add(new BGSIgnoredSystemsDTO(system.Address, system.Name));
                }
            }

            context.SaveChanges();
        }
        #endregion

        #region IgnoredSystems Methods
        public Task AddIgnoreSystem(ulong address, string name, int cmdrId)
        {
            using var context = _contextFactory.CreateDbContext();

            var cmdr = context.JournalCommanders.First(x => x.Id == cmdrId);

            var system = context.CartoIgnoredSystems.Include(x => x.Commanders).FirstOrDefault(x => x.Address == address);

            if (system == null)
            {
                context.CartoIgnoredSystems.Add(new CartoIgnoredSystemsDTO
                {
                    Address = address,
                    Name = name,
                    Commanders = [cmdr]
                });
                context.SaveChanges(true);
                return Task.CompletedTask;
            }
            if (system.Commanders.Contains(cmdr) == false)
            {
                system.Commanders.Add(cmdr);
                context.SaveChanges(true);
            }
            return Task.CompletedTask;
        }

        public Task RemoveIgnoreSystem(ulong address, int cmdrId)
        {
            using var context = _contextFactory.CreateDbContext();

            var cmdr = context.JournalCommanders.First(x => x.Id == cmdrId);

            var system = context.CartoIgnoredSystems.Include(x => x.Commanders).FirstOrDefault(x => x.Address == address && x.Commanders.Contains(cmdr));

            if (system != null)
            {
                system.Commanders.Remove(cmdr);

                if (system.Commanders.Count == 0)
                {
                    context.CartoIgnoredSystems.Remove(system);
                }

                context.SaveChanges();
            }

            return Task.CompletedTask;
        }

        public Dictionary<ulong, string> GetIgnoredCartoSystemsDictionary(int cmdrId)
        {
            using var context = _contextFactory.CreateDbContext();

            var cmdr = context.JournalCommanders.FirstOrDefault(x => x.Id == cmdrId);

            if (cmdr == null)
            {
                return [];
            }
            var systems = context.CartoIgnoredSystems
                .Include(x => x.Commanders)
                .Where(x => x.Commanders.Contains(cmdr));

            return systems.ToDictionary(x => x.Address, x => x.Name);
        }

        public List<IgnoredSystem> GetIgnoredCartoSystems(int cmdrId)
        {
            using var context = _contextFactory.CreateDbContext();

            var cmdr = context.JournalCommanders.FirstOrDefault(x => x.Id == cmdrId);

            if (cmdr == null)
            {
                return [];
            }

            var ret = context.CartoIgnoredSystems
                .Include(x => x.Commanders)
                .Where(x => x.Commanders.Contains(cmdr))
                .OrderBy(x => x.Name)
                .Select(x => new IgnoredSystem(
                    x.Address,
                    x.Name,
                    cmdrId))
                    .ToList();

            return ret;
        }
        #endregion

        #region Boxel Bookmarks
        public async Task<List<BoxelBookmark>> GetBoxelBookmarksAsync(CancellationToken cancellationToken = default)
        {
            await using var db = _contextFactory.CreateDbContext();

            var entities = await db.BoxelBookmarks
                .AsNoTracking()
                .OrderByDescending(b => b.CreatedUtc)
                .ToListAsync(cancellationToken);

            return entities.Select(e => e.ToModel()).ToList();
        }

        public async Task UpsertBoxelBookmarkAsync(BoxelBookmark bookmark, CancellationToken cancellationToken = default)
        {
            await using var db = _contextFactory.CreateDbContext();

            var existing = await db.BoxelBookmarks
                .FirstOrDefaultAsync(b => b.BoxelId == bookmark.BoxelId, cancellationToken);

            if (existing is null)
            {
                db.BoxelBookmarks.Add(BoxelBookmarkDTO.FromModel(bookmark));
            }
            else
            {
                existing.BoxelName = bookmark.BoxelName;
                existing.Note = bookmark.Note;
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        public async Task DeleteBoxelBookmarkAsync(ulong boxelId, CancellationToken cancellationToken = default)
        {
            await using var db = _contextFactory.CreateDbContext();

            await db.BoxelBookmarks
                .Where(b => b.BoxelId == boxelId)
                .ExecuteDeleteAsync(cancellationToken);
        }
        #endregion

        #region Database Management
        public async Task ResetDatabaseAsync(CancellationToken ct = default)
        {
            using var context = _contextFactory.CreateDbContext();

            string? settingsTable = context.Model.FindEntityType(typeof(SettingsDTO))?.GetTableName();

            var excludedTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "__EFMigrationsHistory"
            };
            if (!string.IsNullOrEmpty(settingsTable))
                excludedTables.Add(settingsTable);

            var tablesToClear = context.Model.GetEntityTypes()
                .Select(e => e.GetTableName())
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(name => !excludedTables.Contains(name!))
                .ToList();

            var conn = context.Database.GetDbConnection();
            if (conn.State != System.Data.ConnectionState.Open)
                await conn.OpenAsync(ct);

            await using (var pragmaOff = conn.CreateCommand())
            {
                pragmaOff.CommandText = "PRAGMA foreign_keys = OFF;";
                await pragmaOff.ExecuteNonQueryAsync(ct);
            }

            await using (var tx = await conn.BeginTransactionAsync(ct))
            {
                try
                {
                    foreach (var table in tablesToClear)
                    {
                        await using var cmd = conn.CreateCommand();
                        cmd.Transaction = tx;
                        cmd.CommandText = $"DELETE FROM \"{table}\";";
                        await cmd.ExecuteNonQueryAsync(ct);
                    }

                    await using (var checkSeq = conn.CreateCommand())
                    {
                        checkSeq.Transaction = tx;
                        checkSeq.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'sqlite_sequence';";
                        long hasSeq = Convert.ToInt64(await checkSeq.ExecuteScalarAsync(ct));

                        if (hasSeq > 0)
                        {
                            await using var delSeq = conn.CreateCommand();
                            delSeq.Transaction = tx;
                            delSeq.CommandText = string.IsNullOrEmpty(settingsTable)
                                ? "DELETE FROM sqlite_sequence;"
                                : $"DELETE FROM sqlite_sequence WHERE name <> '{settingsTable}';";
                            await delSeq.ExecuteNonQueryAsync(ct);
                        }
                    }

                    await tx.CommitAsync(ct);
                }
                catch
                {
                    await tx.RollbackAsync(ct);
                    throw;
                }
            }

            await using (var pragmaOn = conn.CreateCommand())
            {
                pragmaOn.CommandText = "PRAGMA foreign_keys = ON;";
                await pragmaOn.ExecuteNonQueryAsync(ct);
            }

            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

            await using var vacuumContext = _contextFactory.CreateDbContext();
            var vConn = vacuumContext.Database.GetDbConnection();
            if (vConn.State != System.Data.ConnectionState.Open)
                await vConn.OpenAsync(ct);

            await using (var checkpoint = vConn.CreateCommand())
            {
                checkpoint.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
                await checkpoint.ExecuteNonQueryAsync(ct);
            }

            await using (var vacuum = vConn.CreateCommand())
            {
                vacuum.CommandText = "VACUUM;";
                await vacuum.ExecuteNonQueryAsync(ct);
            }

        }

        public async Task OnAppShutdownOptimiseAsync(IProgress<ShutdownProgress>? progress = null, CancellationToken ct = default)
        {
            await using var context = _contextFactory.CreateDbContext();
            context.Database.SetCommandTimeout(0);

            await CleanUpAsync(context, progress, ct);

            // Check auto_vacuum mode & reclaim freed pages
            var connection = context.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
                await connection.OpenAsync(ct);

            await using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                SELECT 
                    (SELECT auto_vacuum FROM pragma_auto_vacuum()),
                    (SELECT page_count FROM pragma_page_count()),
                    (SELECT freelist_count FROM pragma_freelist_count()),
                    (SELECT page_size FROM pragma_page_size());
                """;

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                long autoVacuumMode = reader.GetInt64(0); // 0 = NONE, 1 = FULL, 2 = INCREMENTAL
                long totalPages = reader.GetInt64(1);
                long freePages = reader.GetInt64(2);
                long pageSize = reader.GetInt64(3);
                await reader.CloseAsync();

                double freeRatio = totalPages > 0 ? (double)freePages / totalPages : 0;
                long freeBytes = freePages * pageSize;

                if ((autoVacuumMode != 2 && freeBytes > 50L * 1024 * 1024)
                    || (freeRatio > 0.20 && freeBytes > 50L * 1024 * 1024))
                {
                    string sizeText = freeBytes >= 1024L * 1024 * 1024
                        ? $"{freeBytes / (1024.0 * 1024 * 1024):F1} GB"
                        : $"{freeBytes / (1024.0 * 1024):F0} MB";

                    string message = autoVacuumMode != 2
                        ? $"One-time database optimisation ({sizeText} to reclaim)..."
                        : $"Compacting {sizeText} of unused database space...";

                    progress?.Report(new ShutdownProgress(
                        Percentage: 75,
                        Message: message,
                        IsIndeterminate: true));

                    if (autoVacuumMode != 2)
                    {
                        await context.Database.ExecuteSqlRawAsync("PRAGMA auto_vacuum = INCREMENTAL;", ct);
                    }

                    await using var vacuumCmd = connection.CreateCommand();
                    vacuumCmd.CommandText = VacuumSql;
                    vacuumCmd.CommandTimeout = 0;

                    using var reg = ct.Register(() =>
                    {
                        try { vacuumCmd.Cancel(); } catch { /* ignore if already finished */ }
                    });

                    await vacuumCmd.ExecuteNonQueryAsync(ct);
                }
                else if (freePages > 0)
                {
                    progress?.Report(new ShutdownProgress(78, "Reclaiming unused database pages...", IsIndeterminate: false));
                    await context.Database.ExecuteSqlRawAsync("PRAGMA incremental_vacuum(25000);", ct);
                }
            }

            // Checkpoint & truncate the WAL file cleanly
            progress?.Report(new ShutdownProgress(88, "Finalizing database checkpoint...", IsIndeterminate: false));
            await context.Database.ExecuteSqlRawAsync("PRAGMA wal_checkpoint(TRUNCATE);", ct);
        }

        private async Task CleanUpAsync(ODEliteTrackerDbContext context, IProgress<ShutdownProgress>? progress, CancellationToken ct)
        {
            // Delete noisy events (100% parameterized via EF Core)
            progress?.Report(new ShutdownProgress(35, "Cleaning up noisy journal events..."));
            if (IgnoredEventTypes.Count > 0)
            {
                await context.JournalEntries
                    .Where(x => IgnoredEventTypes.Contains(x.EventTypeId))
                    .ExecuteDeleteAsync(ct);
            }

            // Deduplicate snapshot events (keeps latest per Commander + EventType)
            progress?.Report(new ShutdownProgress(42, "Deduplicating journal snapshots..."));
            if (SnapshotEventTypes.Count > 0)
            {
                var snapshotList = SnapshotEventTypes.ToList();
                var paramNames = string.Join(", ", snapshotList.Select((_, i) => $"@p{i}"));
                var parameters = snapshotList
                    .Select((id, i) => new Microsoft.Data.Sqlite.SqliteParameter($"@p{i}", id))
                    .Cast<object>()
                    .ToArray();

                string snapshotSql = $"""
                    DELETE FROM "JournalEntries"
                    WHERE rowid IN (
                        SELECT rowid
                        FROM (
                            SELECT rowid,
                                   ROW_NUMBER() OVER (
                                       PARTITION BY CommanderID, EventTypeId 
                                       ORDER BY TimeStamp DESC, Filename DESC, Offset DESC
                                   ) AS rn
                            FROM "JournalEntries"
                            WHERE EventTypeId IN ({paramNames})
                        )
                        WHERE rn > 1
                    );
                    """;

                await context.Database.ExecuteSqlRawAsync(snapshotSql, parameters, ct);
            }

            // Deduplicate keyed snapshot events (keeps latest per Commander + JSON key)
            progress?.Report(new ShutdownProgress(48, "Consolidating friends & depot snapshots..."));
            await DeduplicateByJsonKeyAsync(context, (int)JournalTypeEnum.Friends, "$.Name", ct);
            await DeduplicateByJsonKeyAsync(context, (int)JournalTypeEnum.ColonisationConstructionDepot, "$.MarketID", ct);

            // Merge any unmerged historical FSSSignalDiscovered rows (exits in < 1 ms once done)
            await MergeHistoricalFssSignalsAsync(context, progress, ct);
            await ShortenFssSignalsAsync(context, progress, ct);

            // Update SQLite query planner index statistics
            progress?.Report(new ShutdownProgress(65, "Optimising database indexes..."));
            await context.Database.ExecuteSqlRawAsync("PRAGMA optimize;", ct);
        }

        private static async Task DeduplicateByJsonKeyAsync(ODEliteTrackerDbContext context, int eventTypeId, string jsonPath, CancellationToken ct)
        {
            await context.Database.ExecuteSqlAsync($"""
                DELETE FROM "JournalEntries"
                WHERE rowid IN (
                    SELECT rowid
                    FROM (
                        SELECT rowid,
                               ROW_NUMBER() OVER (
                                   PARTITION BY CommanderID, json_extract(EventData, {jsonPath})
                                   ORDER BY TimeStamp DESC, Filename DESC, Offset DESC
                               ) AS rn
                        FROM "JournalEntries"
                        WHERE EventTypeId = {eventTypeId}
                    )
                    WHERE rn > 1
                );
                """, ct);
        }


        private async Task MergeHistoricalFssSignalsAsync(ODEliteTrackerDbContext context, IProgress<ShutdownProgress>? progress, CancellationToken ct)
        {
            int singularEventId = (int)JournalTypeEnum.FSSSignalDiscovered;
            int pluralEventId = (int)JournalTypeEnum.FSSSignalsDiscovered;

            // Fast index check — exits in < 1 ms on every shutdown once historical rows are merged
            bool hasUnmerged = await context.JournalEntries
                .AsNoTracking()
                .AnyAsync(x => x.EventTypeId == singularEventId, ct);

            if (!hasUnmerged)
                return;

            progress?.Report(new ShutdownProgress(55, "Merging historical events..."));

            var commanderIds = await context.JournalEntries
                .AsNoTracking()
                .Where(x => x.EventTypeId == singularEventId)
                .Select(x => x.CommanderID)
                .Distinct()
                .ToListAsync(ct);

            foreach (int commanderId in commanderIds)
            {
                ct.ThrowIfCancellationRequested();

                var rawRows = await context.JournalEntries
                    .AsNoTracking()
                    .Where(x => x.CommanderID == commanderId && x.EventTypeId == singularEventId)
                    .OrderBy(x => x.Filename)
                    .ThenBy(x => x.Offset)
                    .ToListAsync(ct);

                if (rawRows.Count == 0)
                    continue;

                var mergedEntries = new List<JournalEntryDTO>();
                JournalEntryDTO? firstRowInGroup = null;
                FSSSignalsDiscoveredEvent.FSSSignalsDiscoveredEventArgs? currentMerged = null;

                void FlushCurrentGroup()
                {
                    if (firstRowInGroup is null || currentMerged is null)
                        return;

                    // Matches your live serialization byte-for-byte
                    string serializedJson = currentMerged.ToJObject().ToString(Formatting.None);

                    mergedEntries.Add(new JournalEntryDTO(
                        firstRowInGroup.Filename,
                        firstRowInGroup.Offset,
                        firstRowInGroup.TimeStamp,
                        firstRowInGroup.CommanderID,
                        pluralEventId,
                        serializedJson));

                    firstRowInGroup = null;
                    currentMerged = null;
                }

                foreach (var row in rawRows)
                {
                    var parsedArgs = JsonConvert.DeserializeObject<FSSSignalDiscoveredEvent.FSSSignalDiscoveredEventArgs>(row.EventData);
                    if (parsedArgs is null)
                        continue;

                    // Group consecutive signals in the same system, matching your live MergeFSSSignals logic
                    if (currentMerged is not null && currentMerged.SystemAddress == parsedArgs.SystemAddress)
                    {
                        currentMerged.AddSignal(parsedArgs);
                    }
                    else
                    {
                        FlushCurrentGroup();
                        firstRowInGroup = row;
                        currentMerged = FSSSignalsDiscoveredEvent.FSSSignalsDiscoveredEventArgs
                            .CreateFromFSSSignalDiscoveredEventArgs(parsedArgs);
                    }
                }

                FlushCurrentGroup();

                // Atomically replace the old singular rows with the merged plural rows
                await using var tx = await context.Database.BeginTransactionAsync(ct);

                await context.JournalEntries
                    .Where(x => x.CommanderID == commanderId && x.EventTypeId == singularEventId)
                    .ExecuteDeleteAsync(ct);

                if (mergedEntries.Count > 0)
                {
                    await context.BulkInsertAsync(mergedEntries, new BulkConfig
                    {
                        BatchSize = 5000,
                        SetOutputIdentity = false,
                        PreserveInsertOrder = false
                    }, cancellationToken: ct);
                }

                await tx.CommitAsync(ct);
            }
        }

        private const string SignalsShortenedSetting = "FssSignalsShortened";

        [GeneratedRegex("""
            ,"(?:SignalName_Localised|SpawningState|SpawningState_Localised|SignalType|SpawningFaction|SpawningFaction_Localised|TimeRemaining|IsStation|ThreatLevel|USSType|USSType_Localised|SpawningPower|OpposingPower)":(?:null|false|0(?:\.0)?)(?=[,}])
            """)]
        private static partial Regex EmptySignalValueRegex();

        /// <summary>
        /// Takes the empty values out of signals saved by older versions, which more than halves them.
        /// Only done once. Stopping it part way is fine, as it carries on the next time.
        /// </summary>
        private async Task ShortenFssSignalsAsync(ODEliteTrackerDbContext context, IProgress<ShutdownProgress>? progress, CancellationToken ct)
        {
            const int batchSize = 1000;

            if (await context.Settings.AsNoTracking().AnyAsync(x => x.Id == SignalsShortenedSetting, ct))
                return;

            await context.Database.OpenConnectionAsync(ct);
            var connection = (Microsoft.Data.Sqlite.SqliteConnection)context.Database.GetDbConnection();

            var ids = new List<long>();
            await using (var find = connection.CreateCommand())
            {
                find.CommandText = $"SELECT rowid FROM \"JournalEntries\" WHERE EventTypeId = {(int)JournalTypeEnum.FSSSignalsDiscovered} ORDER BY rowid";
                await using var reader = await find.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    ids.Add(reader.GetInt64(0));
            }

            for (var start = 0; start < ids.Count; start += batchSize)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report(new ShutdownProgress(55 + (int)(10L * start / ids.Count), $"Shrinking saved signals, only done once ({100L * start / ids.Count}%)..."));

                await using var tx = (Microsoft.Data.Sqlite.SqliteTransaction)await connection.BeginTransactionAsync(ct);
                await using var read = connection.CreateCommand();
                read.Transaction = tx;
                read.CommandText = "SELECT EventData FROM \"JournalEntries\" WHERE rowid = $id";
                var readId = read.Parameters.Add("$id", Microsoft.Data.Sqlite.SqliteType.Integer);

                await using var write = connection.CreateCommand();
                write.Transaction = tx;
                write.CommandText = "UPDATE \"JournalEntries\" SET EventData = $data WHERE rowid = $id";
                var writeId = write.Parameters.Add("$id", Microsoft.Data.Sqlite.SqliteType.Integer);
                var writeData = write.Parameters.Add("$data", Microsoft.Data.Sqlite.SqliteType.Text);

                foreach (var id in ids.Skip(start).Take(batchSize))
                {
                    readId.Value = id;
                    if (await read.ExecuteScalarAsync(ct) is not string data)
                        continue;

                    var shorter = EmptySignalValueRegex().Replace(data, string.Empty);
                    if (shorter.Length == data.Length)
                        continue;

                    writeId.Value = id;
                    writeData.Value = shorter;
                    await write.ExecuteNonQueryAsync(ct);
                }

                await tx.CommitAsync(ct);
            }

            AddSetting(SettingsDTOHelpers.BoolToSettingsDTO(SignalsShortenedSetting, true));
        }
        #endregion
    }
}