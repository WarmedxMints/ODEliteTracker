using EliteJournalReader;
using System.Collections.ObjectModel;

namespace ODEliteTracker.Models.Galaxy
{
    public sealed class BodyVmExampleCollection : ObservableCollection<SystemBodyVmExample> { }
    public record SystemBodyVmExample()
    {
        public PlanetClass PlanetClass { get; set; }
        public string BodyName { get; set; } = string.Empty;
        public string Distance { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
        public int ID { get; set; } = 1;
        public DiscoveryStatus Status { get; set; }
        public ScanState ScanState { get; set; } = ScanState.Fss;
        public PlanetImage PlanetImage
        {
            get
            {
                if (ScanState <= ScanState.SpanshDumpApi)
                    return PlanetImage.Default;

                return PlanetClass switch
                {
                    PlanetClass.MetalRichBody or PlanetClass.HighMetalContentBody or PlanetClass.RockyBody or PlanetClass.IcyBody or PlanetClass.RockyIceBody => PlanetImage.Planet,
                    PlanetClass.EarthlikeBody => PlanetImage.Earth,
                    PlanetClass.WaterWorld or PlanetClass.WaterGiant or PlanetClass.WaterGiantWithLife => PlanetImage.Water,
                    PlanetClass.AmmoniaWorld or PlanetClass.GasGiantWithWaterBasedLife or PlanetClass.GasGiantWithAmmoniaBasedLife or PlanetClass.SudarskyClassIGasGiant or PlanetClass.SudarskyClassIIGasGiant or PlanetClass.SudarskyClassIIIGasGiant or PlanetClass.SudarskyClassIVGasGiant or PlanetClass.SudarskyClassVGasGiant or PlanetClass.HeliumRichGasGiant or PlanetClass.HeliumGasGiant => PlanetImage.Gas,
                    PlanetClass.EdsmValuableBody or PlanetClass.Unknown => PlanetImage.Default,
                    _ => PlanetImage.None,
                };
            }
        }

        public bool IsStar { get; set; }
        public bool IsNonBody { get; set; }
    } 
    public sealed class SystemVmExampleCollection : ObservableCollection<SystemVmExample> { }
    public record SystemVmExample()
    {
        public StarType StarType { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
        public BodyVmExampleCollection Bodies { get; set; } = [];
        public bool KnownToApi { get; set; }
        public bool VisitedByCommander { get; set; }
        public bool HasValuableBodies => Bodies.Count > 0;
    }

}
