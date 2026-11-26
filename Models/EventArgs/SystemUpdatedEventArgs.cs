using EliteJournalReader;
using ODEliteTracker.Models.Galaxy;

namespace ODEliteTracker.Models.EventArgs
{
    public record SystemUpdatedEventArgs(JournalTypeEnum EventType, StarSystem System);
}
