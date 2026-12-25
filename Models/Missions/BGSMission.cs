using EliteJournalReader.Events;
using ODEliteTracker.Models.BGS;

namespace ODEliteTracker.Models.Missions
{
    public sealed class BGSMission(MissionAcceptedEvent.MissionAcceptedEventArgs args,
                                   ulong originAddress,
                                   string originSystemName,
                                   ulong originMarketID,
                                   string originStationName,
                                   bool odyssey) : MissionBase(args,
                                                               originAddress,
                                                               originSystemName,
                                                               originMarketID,
                                                               originStationName,
                                                               odyssey)
    {
        public List<FactionEffects>? FactionEffects { get; private set; }

        /// <summary>The systems where completing it changed the influence of a faction.</summary>
        public IEnumerable<ulong> InfluencedSystems => FactionEffects?
            .SelectMany(x => x.Influence)
            .Where(x => x.Influence != 0)
            .Select(x => x.SystemAddress)
            .Distinct() ?? [];

        internal void ApplyFactionEffects(IReadOnlyList<MissionCompletedEvent.MissionCompletedEventArgs.FactionEffectsDesc> factionEffects)
        {
            FactionEffects = [];
            if (factionEffects is null)
                return;

            foreach (var factionEffect in factionEffects)
            {
                if (string.IsNullOrEmpty(factionEffect.Faction))
                    continue;

                var effect = new FactionEffects(factionEffect);
                FactionEffects.Add(effect);
            }
        }

        internal bool CompletedDuringTimeframe(TickData data)
        {
            return CompletionTime > data.From && CompletionTime < data.To;
        }
    }
}