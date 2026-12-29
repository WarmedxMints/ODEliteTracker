using EliteJournalReader;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using System.Buffers.Binary;
using System.IO;

namespace ODEliteTracker.Database
{
    /// <param name="Size">Of the database, in bytes</param>
    /// <param name="Saving">Roughly how much smaller it could be</param>
    /// <param name="Needed">Free disk space it takes to do it</param>
    public readonly record struct CompactEstimate(long Size, long Saving, long Needed, bool HasRoom)
    {
        public bool IsWorthDoing => Saving >= 5_000_000 && Saving >= Size * 0.02;
    }

    public sealed partial class ODEliteTrackerDatabaseProvider
    {
        /// <summary>
        /// The pages that aren't used are counted, and the space wasted inside the others is worked out from a sample of them.
        /// </summary>
        public Task<CompactEstimate> GetCompactEstimate() => Task.Run(() =>
        {
            using var connection = OpenForCompacting();
            long Pragma(string name)
            {
                using var command = connection.CreateCommand();
                command.CommandText = $"PRAGMA {name}";
                return Convert.ToInt64(command.ExecuteScalar());
            }

            var pageSize = (int)Pragma("page_size");
            var pages = Pragma("page_count");
            var free = Pragma("freelist_count");
            var wasted = (long)(GetWastedShare(connection.DataSource, pageSize) * (pages - free) * pageSize) + GetLongSignalsSaving(connection);

            // It is copied to the temporary folder, then back again next to the database before that is replaced
            var size = pages * pageSize;
            var copy = size - free * pageSize;
            var database = Path.GetPathRoot(Path.GetFullPath(connection.DataSource));
            var temporary = Path.GetPathRoot(Path.GetTempPath());
            var sameDrive = string.Equals(database, temporary, StringComparison.OrdinalIgnoreCase);
            var needed = sameDrive ? copy * 2 : copy;
            var hasRoom = GetFreeSpace(database) >= needed && (sameDrive || GetFreeSpace(temporary) >= needed);

            return new CompactEstimate(size, free * pageSize + wasted, needed, hasRoom);
        });

        /// <summary>What shortening the signals from older versions will save, worked out from some of them. See <see cref="ShortenFssSignalsAsync"/>.</summary>
        private static long GetLongSignalsSaving(SqliteConnection connection)
        {
            const int samples = 500;

            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT rowid FROM JournalEntries WHERE EventTypeId = {(int)JournalTypeEnum.FSSSignalsDiscovered} AND NOT EXISTS (SELECT 1 FROM Settings WHERE Id = '{SignalsShortenedSetting}')";
            var ids = new List<long>();
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                    ids.Add(reader.GetInt64(0));
            }

            command.CommandText = "SELECT EventData FROM JournalEntries WHERE rowid = $id";
            var id = command.Parameters.Add("$id", SqliteType.Integer);
            var step = Math.Max(1, ids.Count / samples);
            long saved = 0, read = 0;
            for (var i = 0; i < ids.Count; i += step, read++)
            {
                id.Value = ids[i];
                if (command.ExecuteScalar() is string data)
                    saved += data.Length - EmptySignalValueRegex().Replace(data, string.Empty).Length;
            }
            return read == 0 ? 0 : saved * ids.Count / read;
        }

        /// <summary>Nothing else can be saved while it runs. If it fails the database is left as it was.</summary>
        /// <returns>How big the database is afterwards, or null if it failed</returns>
        public async Task<long?> CompactAsync()
        {
            try
            {
                return await Task.Run(Compact);
            }
            catch (Exception ex)
            {
                appLog.Error("Database", "Failed to compact the database", ex);
                return null;
            }
        }

        private async Task<long> Compact()
        {
            await using (var context = _contextFactory.CreateDbContext())
            {
                context.Database.SetCommandTimeout(BusyTimeout);
                await CleanUpAsync(context, null, default);
            }

            // Windows can't make the file smaller while other connections have it open
            SqliteConnection.ClearAllPools();
            using var connection = OpenForCompacting();
            void Run(string sql)
            {
                using var command = connection.CreateCommand();
                command.CommandText = sql;
                command.CommandTimeout = BusyTimeout;
                command.ExecuteNonQuery();
            }

            Run("PRAGMA auto_vacuum = INCREMENTAL;");
            Run(VacuumSql);
            Run("PRAGMA wal_checkpoint(TRUNCATE);");
            return new FileInfo(connection.DataSource).Length;
        }

        // Seconds to wait for something else that is saving. It doesn't limit how long the work itself can take
        private const int BusyTimeout = 30;

        // The working copy is as big as the database, so it can't be kept in memory like other temporary data
        private const string VacuumSql = "PRAGMA temp_store = FILE; VACUUM;";

        private SqliteConnection OpenForCompacting()
        {
            using var context = _contextFactory.CreateDbContext();
            var connection = new SqliteConnection(new SqliteConnectionStringBuilder(context.Database.GetConnectionString()) { Pooling = false }.ToString());
            connection.Open();
            return connection;
        }

        private static long GetFreeSpace(string? drive)
        {
            try
            {
                return new DriveInfo(drive!).AvailableFreeSpace;
            }
            catch (Exception)
            {
                // Can't be told for a network folder. It is left as it was if there isn't enough
                return long.MaxValue;
            }
        }

        /// <summary>
        /// Reads some of the file at evenly spread places, and works out how many fewer pages would hold what was found there.
        /// A row isn't split to fill a page, so there is always some space left that compacting can't get back.
        /// </summary>
        private static double GetWastedShare(string path, int pageSize)
        {
            const int places = 100;
            const int pagesEach = 64;
            const int tableLeaf = 13;
            const int indexLeaf = 10;

            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
            var pages = file.Length / pageSize;
            var buffer = new byte[pageSize * pagesEach];
            var tables = new PagePacker(pageSize, true);
            var indexes = new PagePacker(pageSize, false);
            var read = 0;
            var step = Math.Max(pagesEach, pages / places);

            // The first page starts with the file's header
            for (long page = 1; page < pages; page += step)
            {
                file.Position = page * pageSize;
                var count = file.ReadAtLeast(buffer, buffer.Length, false) / pageSize;
                for (var i = 0; i < count; i++)
                {
                    var data = buffer.AsSpan(i * pageSize, pageSize);
                    if (data[0] == tableLeaf)
                        tables.Add(data);
                    else if (data[0] == indexLeaf)
                        indexes.Add(data);
                }
                read += count;
            }
            return read == 0 ? 0 : (tables.Saved + indexes.Saved) / (double)read;
        }

        /// <summary>
        /// Puts the rows of pages into as few as they fit in, the way SQLite does when it copies a database.
        /// See "B-tree Pages" and "Cell Payload Overflow Pages" in https://www.sqlite.org/fileformat2.html
        /// </summary>
        private sealed class PagePacker(int pageSize, bool isTable)
        {
            private const int HeaderSize = 8;

            private readonly int mostInPage = isTable ? pageSize - 35 : (pageSize - 12) * 64 / 255 - 23;
            private readonly int leastInPage = (pageSize - 12) * 32 / 255 - 23;
            private int before;
            private int after;
            private int room;

            public int Saved => Math.Max(0, before - after);

            public void Add(ReadOnlySpan<byte> page)
            {
                before++;
                var count = BinaryPrimitives.ReadUInt16BigEndian(page[3..]);
                for (var i = 0; i < count && HeaderSize + i * 2 + 2 <= page.Length; i++)
                {
                    var at = (int)BinaryPrimitives.ReadUInt16BigEndian(page[(HeaderSize + i * 2)..]);
                    if (at >= page.Length)
                        continue;

                    var size = GetSize(page[at..]) + 2;
                    if (size > room)
                    {
                        after++;
                        room = pageSize - HeaderSize;
                    }
                    room -= size;
                }
            }

            private int GetSize(ReadOnlySpan<byte> cell)
            {
                var header = ReadNumber(cell, out var payload);
                if (isTable)
                    header += ReadNumber(cell[header..], out _);

                if (payload <= mostInPage)
                    return Math.Max(4, header + (int)payload);

                // The rest of it is in pages of its own, with the number of the first one kept here
                var kept = leastInPage + (int)((payload - leastInPage) % (pageSize - 4));
                return header + (kept <= mostInPage ? kept : leastInPage) + 4;
            }

            private static int ReadNumber(ReadOnlySpan<byte> from, out long value)
            {
                value = 0;
                for (var i = 0; i < Math.Min(9, from.Length); i++)
                {
                    if (i == 8)
                    {
                        value = value << 8 | from[i];
                        return 9;
                    }
                    value = value << 7 | (long)(from[i] & 0x7F);
                    if (from[i] < 0x80)
                        return i + 1;
                }
                return from.Length;
            }
        }
    }
}
