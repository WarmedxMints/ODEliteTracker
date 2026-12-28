using EliteJournalReader;
using ODMVVM.Models.Influence;

namespace ODEliteTracker.Extensions
{
    public static class FactionVisitExtensions
    {
        public static FactionVisit ToVisit(this IEnumerable<Faction> factions, DateTime time)
            => new(time, [.. factions.Select(x => new VisitedFaction(x.Name, x.Allegiance ?? string.Empty, x.Government ?? string.Empty, x.Influence,
                                                                     GetNames(x.ActiveStates), GetNames(x.PendingStates), GetNames(x.RecoveringStates)))]);

        private static List<string> GetNames(IEnumerable<FactionStateChange>? states) => [.. (states ?? []).Select(x => x.State).OfType<string>()];
    }
}
