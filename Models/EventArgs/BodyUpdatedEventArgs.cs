using EliteJournalReader;
using ODEliteTracker.Models.Galaxy;

namespace ODEliteTracker.Models.EventArgs
{
    public record BodyUpdatedEventArgs(JournalTypeEnum EventType, SystemBody Body);
}
