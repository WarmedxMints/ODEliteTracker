using Microsoft.EntityFrameworkCore;

namespace ODEliteTracker.Database.DTOs
{
    public enum RouteBucketRole
    {
        None,
        Start,
        Target,
    }

    public enum RouteBucketSource
    {
        NavRoute,
        Journal,
        Spansh,
        Edsm,
    }

    public enum RouteBucketColony
    {
        None,
        /// <summary>Claimed, but the first station isn't finished.</summary>
        Unfinished,
        Colonised,
    }

    /// <summary>A system the colony route finder can use.</summary>
    [PrimaryKey(nameof(CommanderID), nameof(SystemAddress))]
    public sealed class RouteBucketSystemDTO
    {
        public int CommanderID { get; set; }
        public ulong SystemAddress { get; set; }
        public string SystemName { get; set; } = string.Empty;
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }
        public string StarClass { get; set; } = string.Empty;
        public RouteBucketRole Role { get; set; }
        public RouteBucketSource Source { get; set; }
        /// <summary>The last that Spansh and EDSM knew of it.</summary>
        public RouteBucketColony Colony { get; set; }
        public string ControllingFaction { get; set; } = string.Empty;
        /// <summary>One a line, those with a station that sells claims.</summary>
        public string ClaimFactions { get; set; } = string.Empty;
    }
}
