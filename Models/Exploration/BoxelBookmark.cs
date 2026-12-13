using ODEliteTracker.Models.Galaxy;

namespace ODEliteTracker.Models.Exploration
{
    public sealed record BoxelBookmark(ulong BoxelId,
                                       string BoxelName,
                                       char MassCode,
                                       ulong SeedSystemAddress,
                                       string SeedSystemName,
                                       Position SeedStarPos,
                                       DateTime CreatedUtc)
    {
        public string DisplayTitle => $"{BoxelName} ({MassCode})";
        public string? Note { get; set; } = null;
    }
}