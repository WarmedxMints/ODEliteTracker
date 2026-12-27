using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Models.Engineering;
using ODMVVM.Helpers.Engineering;
using System.Collections.Concurrent;

namespace ODEliteTracker.Stores
{
    public sealed partial class EngineeringDataStore
    {
        public EngineerStanding? GetEngineer(string name) => engineers.GetValueOrDefault(name);

        /// <summary>The ranks that come with a permit. Null until known.</summary>
        private sealed record PermitRanks(bool IsElite, FederationRank Federation, EmpireRank Empire);
        private PermitRanks? ranks;

        /// <summary>Whether the commander's rank gets them the permit. Null if that can't be told.</summary>
        public bool? HasRankFor(SystemPermit permit) => (permit, ranks) switch
        {
            (_, null) => null,
            (SystemPermit.Elite, { } known) => known.IsElite,
            (SystemPermit.PettyOfficer, { } known) => known.Federation >= FederationRank.PettyOfficer,
            (SystemPermit.Squire, { } known) => known.Empire >= EmpireRank.Squire,
            _ => null
        };

        private void UpdateRanks(RankEvent.RankEventArgs rank) =>
            SetRanks(new(rank.Combat >= CombatRank.Elite || rank.Trade >= TradeRank.Elite || rank.Explore >= ExplorationRank.Elite
                         || rank.CQC >= CQCRank.Elite || rank.Soldier >= MercenaryRank.Elite || rank.Exobiologist >= ExobiologistRank.Elite,
                         rank.Federation, rank.Empire));

        private void UpdateRanks(PromotionEvent.PromotionEventArgs promotion)
        {
            //Only gives the rank that went up. All of them are listed at login
            if (ranks == null)
                return;

            SetRanks(new(ranks.IsElite || promotion.Combat >= CombatRank.Elite || promotion.Trade >= TradeRank.Elite || promotion.Explore >= ExplorationRank.Elite
                         || promotion.CQC >= CQCRank.Elite || promotion.Soldier >= MercenaryRank.Elite || promotion.Mercenary >= MercenaryRank.Elite
                         || promotion.Exobiologist >= ExobiologistRank.Elite,
                         promotion.Federation ?? ranks.Federation, promotion.Empire ?? ranks.Empire));
        }

        private void SetRanks(PermitRanks updated)
        {
            if (updated == ranks)
                return;

            ranks = updated;

            if (IsLive)
                EngineersUpdated.Invoke(this, EventArgs.Empty);
        }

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
