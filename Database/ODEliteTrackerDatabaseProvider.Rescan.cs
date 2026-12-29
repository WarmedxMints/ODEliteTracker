using EliteJournalReader;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODJournalDatabase.Database.DTOs;
using ODJournalDatabase.JournalManagement;

namespace ODEliteTracker.Database
{
    public sealed partial class ODEliteTrackerDatabaseProvider
    {
        private const int fssSignals = (int)JournalTypeEnum.FSSSignalsDiscovered;

        /// <summary>False for what isn't kept, only has its newest kept, or is put together from more than one line.</summary>
        public static bool IsAlwaysSaved(JournalTypeEnum type)
            => type != JournalTypeEnum.FSSSignalDiscovered
            && type != JournalTypeEnum.Market
            && (int)type != fssSignals
            && !IgnoredEventTypes.Contains((int)type)
            && !SnapshotEventTypes.Contains((int)type)
            && !KeyedSnapshotEventTypes.Contains((int)type);

        /// <summary>Where the entries of a journal were saved, and what they are.</summary>
        public Dictionary<long, int> GetSavedPlaces(string filename)
        {
            using var context = _contextFactory.CreateDbContext();
            return context.JournalEntries.AsNoTracking()
                                         .Where(x => x.Filename == filename)
                                         .Select(x => new { x.Offset, x.EventTypeId })
                                         .ToDictionary(x => x.Offset, x => x.EventTypeId);
        }

        /// <summary>
        /// Makes what is saved for a journal match what is in it. Entries in the wrong place are moved instead of being read again,
        /// as some have details that were added when they happened.
        /// </summary>
        /// <param name="entries">Everything in the journal, without their commander</param>
        public (int Added, int Removed) CorrectJournal(string filename, List<JournalEntry> entries)
        {
            using var context = _contextFactory.CreateDbContext();
            var saved = context.JournalEntries.AsNoTracking().Where(x => x.Filename == filename).ToList();
            if (saved.Count == 0)
                return (0, 0);

            // Whoever it was saved for, as they could have been migrated since
            var commander = saved.GroupBy(x => x.CommanderID).MaxBy(x => x.Count())!.Key;
            var kept = saved.Where(x => IsAlwaysSaved((JournalTypeEnum)x.EventTypeId)).ToList();
            var wanted = entries.Where(x => IsAlwaysSaved(x.EventType)).ToList();

            // More than one of the same can happen in a second, and only what they say tells those apart
            var twins = wanted.GroupBy(x => (x.EventType, x.TimeStamp)).Where(x => x.Count() > 1).Select(x => x.Key).ToHashSet();
            var places = wanted.ToDictionary(x => x.Offset);
            var right = kept.Where(x => places.TryGetValue(x.Offset, out var entry) && Same(x, entry)).ToDictionary(x => x.Offset);
            var misplaced = kept.Where(x => !right.ContainsKey(x.Offset)).ToList();

            var remove = new List<JournalEntryDTO>();
            var insert = new List<JournalEntryDTO>();
            var add = new List<JournalEntry>();
            var removed = 0;

            var byTime = misplaced.GroupBy(x => (x.EventTypeId, x.TimeStamp)).ToDictionary(x => x.Key, x => x.OrderBy(y => y.Offset).ToList());
            var doubles = new List<JournalEntry>();
            foreach (var entry in wanted)
            {
                if (right.ContainsKey(entry.Offset))
                    doubles.Add(entry);
                else if (Take(entry) is { } moved)
                    insert.Add(moved with { Offset = entry.Offset });
                else
                    add.Add(entry);
            }
            foreach (var entry in doubles)
            {
                if (Take(entry) is not { } copy)
                    continue;
                removed++;
                var original = right[entry.Offset];
                if (JObject.Parse(copy.EventData).Count > JObject.Parse(original.EventData).Count)
                {
                    remove.Add(original);
                    insert.Add(copy with { Offset = entry.Offset });
                }
            }

            JournalEntryDTO? Take(JournalEntry entry)
            {
                if (!byTime.TryGetValue(((int)entry.EventType, entry.TimeStamp), out var candidates) || candidates.Count == 0)
                    return null;

                var line = JObject.Parse(entry.RawJson!);
                var found = candidates.Find(x => IsFrom(JObject.Parse(x.EventData), line));
                if (found is null)
                    return null;
                candidates.Remove(found);
                remove.Add(found);
                return found;
            }

            // It can have more than the line in the journal, but not less
            static bool IsFrom(JObject saved, JObject line) => line.Properties().All(x => JToken.DeepEquals(x.Value, saved[x.Name]));

            // Signals are saved together. How many there are in each depends on whether they were read as they happened
            var savedSignals = saved.Where(x => x.EventTypeId == fssSignals).ToList();
            var signals = entries.Where(x => (int)x.EventType == fssSignals).ToList();
            if (signals.Count > 0 && !savedSignals.Select(x => x.Offset).ToHashSet().SetEquals(signals.Select(x => x.Offset)))
            {
                remove.AddRange(savedSignals);
                insert.AddRange(signals.Select(x => new JournalEntryDTO(filename, x.Offset, x.TimeStamp, commander, fssSignals, x.OriginalEvent!.ToString(Formatting.None))));
            }

            // What is left in the way isn't in the journal at all, but the place belongs to something that is
            var taken = insert.Select(x => x.Offset).Concat(add.Select(x => x.Offset)).ToHashSet();
            remove.AddRange(saved.Where(x => taken.Contains(x.Offset)));

            insert.AddRange(add.Select(x => new JournalEntryDTO(filename, x.Offset, x.TimeStamp, commander, (int)x.EventType, x.RawJson!)));

            using var transaction = context.Database.BeginTransaction();
            foreach (var offset in remove.Select(x => x.Offset).Distinct())
                context.JournalEntries.Where(x => x.Filename == filename && x.Offset == offset).ExecuteDelete();
            context.JournalEntries.AddRange(insert);
            context.SaveChanges();
            transaction.Commit();
            _cachedOffsetsFilename = null;

            // Only saved if they are newer than what there is
            var snapshots = entries.Where(x => SnapshotEventTypes.Contains((int)x.EventType) || KeyedSnapshotEventTypes.Contains((int)x.EventType)).ToList();
            foreach (var snapshot in snapshots)
                snapshot.CommanderID = commander;
            AddJournalEntries(snapshots);
            return (add.Count, removed);

            bool Same(JournalEntryDTO x, JournalEntry y)
                => x.EventTypeId == (int)y.EventType
                && x.TimeStamp == y.TimeStamp
                && (!twins.Contains((y.EventType, y.TimeStamp)) || x.EventData == y.RawJson || IsFrom(JObject.Parse(x.EventData), JObject.Parse(y.RawJson!)));
        }
    }
}
