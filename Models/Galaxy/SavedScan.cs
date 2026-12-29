using EliteJournalReader;

namespace ODEliteTracker.Models.Galaxy
{
    /// <summary>A scan, or something else that says what is in a system, from the database that isn't in use, as it is older than Log Age or another commander's.</summary>
    /// <param name="Commander">Whose journal it is from. Empty if they have been removed since.</param>
    public sealed record SavedScan(JournalEventArgs Scan, string Commander);
}
