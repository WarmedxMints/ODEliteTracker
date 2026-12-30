using EliteJournalReader;
using EliteJournalReader.Events;
using Microsoft.EntityFrameworkCore;
using ODEliteTracker.Models.Galaxy;
using System.Data.Common;

namespace ODEliteTracker.Database
{
    public sealed partial class ODEliteTrackerDatabaseProvider
    {
        // These two have to stay exactly as they were when the index was made, or it won't be used.
        // The address is taken from the text, as SQLite's JSON functions fail on anything that isn't valid
        internal const string ScanSystemSql = "CAST(substr(EventData, instr(EventData, '\"SystemAddress\":') + 16, 21) AS INTEGER)";
        /// <summary>FSSAllBodiesFound, FSSDiscoveryScan, FSSBodySignals, SAASignalsFound, Scan and ScanBaryCentre.</summary>
        internal const string ScanFilterSql = "EventTypeId IN (96, 102, 104, 197, 198, 199)";

        /// <summary>
        /// Everything scanned in a system by any commander, however long ago. Oldest first, with their arrival there at the end.
        /// </summary>
        public Task<List<SavedScan>> GetSystemScansAsync(ulong address) => Task.Run(() =>
        {
            using var context = _contextFactory.CreateDbContext();
            context.Database.OpenConnection();
            var connection = context.Database.GetDbConnection();

            var ret = ReadScans(connection, $"{ScanFilterSql} AND {ScanSystemSql} = {(long)address} ORDER BY TimeStamp", out var commander, out var time);
            if (ret.Count > 0 && GetArrival(connection, address, commander, time) is { } arrival)
                ret.Add(arrival);
            return ret;
        });

        /// <summary>
        /// Every system you have jumped to or been in, across all commanders, with its galaxy
        /// position; one entry per system. Used to seed candidates from your own travels.
        /// </summary>
        public Task<List<(ulong Address, string Name, Position Position)>> GetVisitedSystemsAsync() => Task.Run(() =>
        {
            using var context = _contextFactory.CreateDbContext();
            context.Database.OpenConnection();
            var connection = context.Database.GetDbConnection();

            using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT EventData FROM JournalEntries " +
                $"WHERE EventTypeId IN ({(int)JournalTypeEnum.FSDJump}, {(int)JournalTypeEnum.Location}, {(int)JournalTypeEnum.CarrierJump}) " +
                $"GROUP BY {ScanSystemSql}";

            var ret = new Dictionary<ulong, (ulong, string, Position)>();
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                StarSystem? system = JournalWatcher.GetEventData(reader.GetString(0)) switch
                {
                    FSDJumpEvent.FSDJumpEventArgs jump => new(jump),
                    LocationEvent.LocationEventArgs location => new(location),
                    CarrierJumpEvent.CarrierJumpEventArgs carrier => new(carrier),
                    _ => null,
                };
                if (system is { Address: > 0, Position: not null } && !string.IsNullOrEmpty(system.Name))
                    ret[system.Address] = (system.Address, system.Name, system.Position);
            }
            return ret.Values.ToList();
        });

        /// <summary>Scans don't say where a system is, but the jump before them does.</summary>
        private static SavedScan? GetArrival(DbConnection connection, ulong address, int commander, string time)
        {
            foreach (var type in (JournalTypeEnum[])[JournalTypeEnum.FSDJump, JournalTypeEnum.Location, JournalTypeEnum.CarrierJump])
            {
                var last = ReadScans(connection, $"CommanderID = {commander} AND EventTypeId = {(int)type} AND TimeStamp <= '{time}' ORDER BY TimeStamp DESC LIMIT 1", out _, out _);
                var found = last.FirstOrDefault()?.Scan switch
                {
                    FSDJumpEvent.FSDJumpEventArgs jump => jump.SystemAddress,
                    LocationEvent.LocationEventArgs location => location.SystemAddress,
                    CarrierJumpEvent.CarrierJumpEventArgs carrier => carrier.SystemAddress,
                    _ => 0ul,
                };
                if (found == address)
                    return last[0];
            }
            return null;
        }

        /// <param name="commander">Whose the first of them is.</param>
        /// <param name="time">When the first of them was, as it is saved.</param>
        private static List<SavedScan> ReadScans(DbConnection connection, string where, out int commander, out string time)
        {
            commander = 0;
            time = string.Empty;

            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT EventData, (SELECT Name FROM \"JournalCommanders\" WHERE Id = CommanderID), CommanderID, TimeStamp FROM \"JournalEntries\" WHERE {where}";

            var ret = new List<SavedScan>();
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (time.Length == 0)
                    (commander, time) = (reader.GetInt32(2), reader.GetString(3));

                try
                {
                    if (JournalWatcher.GetEventData(reader.GetString(0)) is { } scan)
                        ret.Add(new(scan, reader.IsDBNull(1) ? string.Empty : reader.GetString(1)));
                }
                catch (Newtonsoft.Json.JsonException)
                {
                    // One that can't be read is no reason to go without the rest
                }
            }
            return ret;
        }
    }
}
