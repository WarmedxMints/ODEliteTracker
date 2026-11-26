using Microsoft.EntityFrameworkCore;
using ODJournalDatabase.Database.DTOs;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ODEliteTracker.Database.DTOs
{
    [Index(nameof(Address))]
    public sealed class CartoIgnoredSystemsDTO
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.None)]
        public ulong Address { get; set; }
        public required string Name { get; set; }
        public List<JournalCommanderDTO> Commanders { get; set; } = [];
    }
}
