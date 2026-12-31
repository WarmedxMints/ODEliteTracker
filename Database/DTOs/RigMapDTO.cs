using System.ComponentModel.DataAnnotations;

namespace ODEliteTracker.Database.DTOs
{
    /// <summary>Where rigs were put at a mining location. For every commander, as the place is the same for them all.</summary>
    public sealed class RigMapDTO
    {
        [Key]
        public int Id { get; set; }
        /// <summary>The RigMap.</summary>
        public string Text { get; set; } = string.Empty;
    }
}
