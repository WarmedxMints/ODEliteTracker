using EliteJournalReader;
using ODExobiology;

namespace ODEliteTracker.Models.Exploration
{
    public sealed class OrganicVariant
    {
        public string VariantCodex = string.Empty;
        public string EnglishName = string.Empty;
        public string LocalName { get; set; } = string.Empty;
        public VariantColours Colour = VariantColours.Unknown;
        public PlanetMaterial Material = PlanetMaterial.None;
        public StarType StarType = StarType.Unknown;
        public bool NewCodexEntry = false;
        public VariantChance Chance = VariantChance.NotPresent;
        public bool Confirmed { get; set; }

        //When adding from codex scan
        public OrganicVariant(string variantCodex, string englishName)
        {
            VariantCodex = variantCodex;
            EnglishName = englishName;
            Confirmed = true;
        }

        public OrganicVariant(VariantResult result)
        {
            VariantCodex = result.VariantCodex;
            EnglishName = result.EnglishName;
            Colour = result.Colour;
            Material = result.Material;
            StarType = result.StarType;
            NewCodexEntry = result.NewCodexEntry;
            Chance = result.Chance;
        }
    }
}
