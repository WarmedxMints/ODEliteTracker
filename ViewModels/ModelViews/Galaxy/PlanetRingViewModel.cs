using ODEliteTracker.Localisation;
using EliteJournalReader.Events;
using ODEliteTracker.Helpers;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.Galaxy
{
    public sealed class PlanetRingViewModel(PlanetRing ring, string ownerName) : ODObservableObject
    {
        public string Name => ring.Name.Replace(ownerName, "").Trim();
        public string RingClass => GetRingClass(ring.RingClass);
        public string MassMT => ring.MassMT.ToString("N0");
        public string InnRad => SystemBodyHelpers.FormatMeters(ring.InnerRad);
        public string OutRad => SystemBodyHelpers.FormatMeters(ring.OuterRad);
        private static string GetRingClass(string ringClass)
        {
            switch (ringClass)
            {
                case "eRingClass_Icy":
                    return Loc.Get("Icy");
                case "eRingClass_Metalic":
                    return Loc.Get("Metallic");
                case "eRingClass_MetalRich":
                    return Loc.Get("Metal Rich");
                case "eRingClass_Rocky":
                    return Loc.Get("Rock");
            }
            return Loc.Get("Unknown");
        }
    }
}