using Microsoft.EntityFrameworkCore;

namespace ODEliteTracker.Database.DTOs
{
    [PrimaryKey(nameof(CommanderID), nameof(SystemAddress))]
    public sealed class ColonyPlanDTO
    {
        public int CommanderID { get; set; }
        public ulong SystemAddress { get; set; }
        public string SystemName { get; set; } = string.Empty;
        /// <summary>The ColonyPlan.</summary>
        public string Json { get; set; } = string.Empty;
    }
}
