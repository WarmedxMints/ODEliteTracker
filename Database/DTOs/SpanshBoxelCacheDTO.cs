using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ODEliteTracker.Database.DTOs
{
    public sealed class SpanshBoxelCacheDTO
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.None)]
        public long BoxelId { get; set; }

        public bool IncludesNeighbours { get; set; }

        public long LastAccessedUtcTicks { get; set; }

        public long CachedAtUtcTicks { get; set; }

        public byte[] CompressedSystems { get; set; } = [];
    }
}