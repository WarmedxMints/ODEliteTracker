using Microsoft.EntityFrameworkCore;

namespace ODEliteTracker.Database.DTOs
{
    /// <summary>A species or colour the commander says they have found, for when the journals of it are missing</summary>
    [PrimaryKey(nameof(CommanderID), nameof(Region), nameof(Codex))]
    public sealed class MarkedOrganicDTO
    {
        public int CommanderID { get; set; }
        /// <summary>A GalacticRegions value, or 0 if they didn't say which region</summary>
        public int Region { get; set; }
        public string Codex { get; set; } = string.Empty;
    }
}
