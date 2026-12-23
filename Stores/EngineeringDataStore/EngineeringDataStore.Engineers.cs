using EliteJournalReader.Events;
using ODEliteTracker.Models.Engineering;
using System.Collections.Concurrent;

namespace ODEliteTracker.Stores
{
    public sealed partial class EngineeringDataStore
    {
        public EngineerStanding? GetEngineer(string name) => engineers.GetValueOrDefault(name);

        private static ConcurrentDictionary<string, EngineerStanding> NewEngineers() => new(StringComparer.OrdinalIgnoreCase);

        private void UpdateEngineers(EngineerProgressEvent.EngineerProgressEventArgs progress)
        {
            //Every engineer is listed at login, then one at a time as they change. Matched by name, as some journals leave out the ID
            if (progress.Engineers != null)
            {
                var updated = NewEngineers();

                foreach (var engineer in progress.Engineers.Where(x => !string.IsNullOrEmpty(x.Engineer)))
                    updated[engineer.Engineer] = GetStanding(engineer, null);

                engineers = updated;
            }
            else if (!string.IsNullOrEmpty(progress.Engineer))
            {
                engineers[progress.Engineer] = GetStanding(progress, engineers.GetValueOrDefault(progress.Engineer));
            }

            if (IsLive)
                EngineersUpdated.Invoke(this, EventArgs.Empty);
        }

        private static EngineerStanding GetStanding(EngineerProgressEvent.EngineerProgressEventArgs progress, EngineerStanding? previous)
        {
            //Going up a rank only gives the new rank, which needs the engineer to be unlocked
            var status = Enum.TryParse<EngineerProgress>(progress.Progress, true, out var parsed) ? parsed
                : progress.Progress == null && progress.Rank > 0 ? EngineerProgress.Unlocked
                : previous?.Progress ?? EngineerProgress.Unknown;

            return new(progress.EngineerID, progress.Engineer, status,
                       progress.Rank ?? previous?.Rank ?? 0, progress.RankProgress ?? 0);
        }
    }
}
