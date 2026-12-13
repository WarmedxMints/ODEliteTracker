using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Galaxy;
using System.ComponentModel.DataAnnotations;

namespace ODEliteTracker.Database.DTOs
{
    public sealed class BoxelBookmarkDTO
    {
        [Key]
        public ulong BoxelId { get; set; }

        [Required]
        public string BoxelName { get; set; } = string.Empty;

        public char MassCode { get; set; }

        public ulong SeedSystemAddress { get; set; }

        [Required]
        public string SeedSystemName { get; set; } = string.Empty;

        public double SeedX { get; set; }
        public double SeedY { get; set; }
        public double SeedZ { get; set; }

        public DateTime CreatedUtc { get; set; }
        public string? Note { get; set; }

        public BoxelBookmark ToModel() => new(
            BoxelId,
            BoxelName,
            MassCode,
            SeedSystemAddress,
            SeedSystemName,
            new Position(SeedX, SeedY, SeedZ),
            CreatedUtc)
        {
            Note = Note
        };

        public static BoxelBookmarkDTO FromModel(BoxelBookmark model) => new()
        {
            BoxelId = model.BoxelId,
            BoxelName = model.BoxelName,
            MassCode = model.MassCode,
            SeedSystemAddress = model.SeedSystemAddress,
            SeedSystemName = model.SeedSystemName,
            SeedX = model.SeedStarPos.X,
            SeedY = model.SeedStarPos.Y,
            SeedZ = model.SeedStarPos.Z,
            CreatedUtc = model.CreatedUtc,
            Note = model.Note
        };
    }
}