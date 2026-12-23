using EliteJournalReader.Events;
using Newtonsoft.Json;
namespace ODEliteTracker.Models.Spansh
{
    public sealed class Position
    {
        [JsonProperty("x")]
        public double X { get; set; }

        [JsonProperty("y")]
        public double Y { get; set; }

        [JsonProperty("z")]
        public double Z { get; set; }
    }

    public partial class ControllingFaction
    {
        [JsonProperty("allegiance")]
        public string? Allegiance { get; set; }

        [JsonProperty("government")]
        public string? Government { get; set; }

        [JsonProperty("name")]
        public string? Name { get; set; }
    }

    public sealed class SpanshSystemApiDump
    {
        public SpanshSystem? System { get; set; }
    }
    public sealed class SpanshSystem
    {
        /// <summary>EDSM doesn't give the position along with the bodies.</summary>
        [JsonIgnore]
        public bool HasPosition { get; set; } = true;

        [JsonProperty("allegiance")]
        public string? Allegiance { get; set; }

        [JsonProperty("bodies")]
        public IReadOnlyList<SpanshBody> Bodies { get; set; } = [];

        [JsonProperty("bodyCount")]
        public int BodyCount { get; set; }

        [JsonProperty("controllingFaction")]
        public ControllingFaction? ControllingFaction { get; set; }

        [JsonProperty("coords")]
        public Position Coords { get; set; } = new();

        [JsonProperty("date")]
        public DateTimeOffset Date { get; set; }

        [JsonProperty("factions")]
        public IReadOnlyList<SpanshFaction>? Factions { get; set; }

        [JsonProperty("government")]
        public string? Government { get; set; }

        [JsonProperty("id64")]
        public ulong Id64 { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; } = string.Empty;

        [JsonProperty("population")]
        public long Population { get; set; }

        [JsonProperty("primaryEconomy")]
        public string? PrimaryEconomy { get; set; }

        [JsonProperty("secondaryEconomy")]
        public string? SecondaryEconomy { get; set; }

        [JsonProperty("security")]
        public string? Security { get; set; }

        [JsonProperty("stations")]
        public IReadOnlyList<SpanshStation> Stations { get; set; } = [];

        //[JsonProperty("timestamps")]
        //public SystemTimestamps Timestamps { get; set; }
    }

    public partial class Ring
    {
        [JsonProperty("name")]
        public string Name { get; set; } = string.Empty;

        [JsonProperty("type")]
        public string Type { get; set; } = string.Empty;

        [JsonProperty("mass")]
        public double Mass { get; set; }

        [JsonProperty("innerRadius")]
        public double InnerRadius { get; set; }

        [JsonProperty("outerRadius")]
        public double OuterRadius { get; set; }

        [JsonProperty("id64")]
        public double Id64 { get; set; }

        [JsonProperty("signals")]
        public RingSignals? Signals { get; set; }
    }

    public partial class RingSignals
    {
        [JsonProperty("signals")]
        public IReadOnlyDictionary<string, double>? Signals { get; set; }

        [JsonProperty("updateTime")]
        public string UpdateTime { get; set; } = string.Empty;
    }

    public sealed class SpanshBody
    {
        /// <summary>EDSM has nearly the same details, so they are read the same way.</summary>
        [JsonIgnore]
        public bool IsFromEdsm { get; set; }

        [JsonProperty("argOfPeriapsis")]
        public double ArgOfPeriapsis { get; set; }

        [JsonProperty("ascendingNode")]
        public double AscendingNode { get; set; }

        [JsonProperty("bodyId")]
        public int BodyId { get; set; }

        [JsonProperty("id64")]
        public ulong Id64 { get; set; }

        [JsonProperty("meanAnomaly")]
        public double MeanAnomaly { get; set; }

        [JsonProperty("name")]
        public required string Name { get; set; }

        [JsonProperty("orbitalEccentricity")]
        public double OrbitalEccentricity { get; set; }

        [JsonProperty("orbitalInclination")]
        public double OrbitalInclination { get; set; }

        [JsonProperty("orbitalPeriod")]
        public double OrbitalPeriod { get; set; }

        [JsonProperty("semiMajorAxis")]
        public double SemiMajorAxis { get; set; }

        [JsonProperty("stations")]
        public IReadOnlyList<SpanshStation> Stations { get; set; } = [];

        [JsonProperty("timestamps")]
        public BodyTimestamps? Timestamps { get; set; }

        [JsonProperty("type")]
        public string Type { get; set; } = string.Empty;

        [JsonProperty("updateTime")]
        public DateTimeOffset UpdateTime { get; set; }

        [JsonProperty("absoluteMagnitude", NullValueHandling = NullValueHandling.Ignore)]
        public double? AbsoluteMagnitude { get; set; }

        [JsonProperty("age", NullValueHandling = NullValueHandling.Ignore)]
        public long? Age { get; set; }

        [JsonProperty("axialTilt", NullValueHandling = NullValueHandling.Ignore)]
        public double? AxialTilt { get; set; }

        [JsonProperty("distanceToArrival", NullValueHandling = NullValueHandling.Ignore)]
        public double? DistanceToArrival { get; set; }

        [JsonProperty("luminosity", NullValueHandling = NullValueHandling.Ignore)]
        public string? Luminosity { get; set; }

        [JsonProperty("mainStar", NullValueHandling = NullValueHandling.Ignore)]
        public bool? MainStar { get; set; }

        [JsonProperty("parents", NullValueHandling = NullValueHandling.Ignore), JsonConverter(typeof(BodyParentConverter))]
        public IReadOnlyList<BodyParent>? Parents { get; set; }

        [JsonProperty("rotationalPeriod", NullValueHandling = NullValueHandling.Ignore)]
        public double? RotationalPeriod { get; set; }

        [JsonProperty("solarMasses", NullValueHandling = NullValueHandling.Ignore)]
        public double? SolarMasses { get; set; }

        [JsonProperty("solarRadius", NullValueHandling = NullValueHandling.Ignore)]
        public double? SolarRadius { get; set; }

        [JsonProperty("spectralClass", NullValueHandling = NullValueHandling.Ignore)]
        public string? SpectralClass { get; set; }

        [JsonProperty("subType", NullValueHandling = NullValueHandling.Ignore)]
        public string? SubType { get; set; }

        [JsonProperty("surfaceTemperature", NullValueHandling = NullValueHandling.Ignore)]
        public double? SurfaceTemperature { get; set; }

        [JsonProperty("belts", NullValueHandling = NullValueHandling.Ignore)]
        public IReadOnlyList<Ring>? Belts { get; set; }

        [JsonProperty("atmosphereComposition", NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<string, double>? AtmosphereComposition { get; set; }

        [JsonProperty("atmosphereType")]
        public string? AtmosphereType { get; set; }

        [JsonProperty("earthMasses", NullValueHandling = NullValueHandling.Ignore)]
        public double? EarthMasses { get; set; }

        [JsonProperty("gravity", NullValueHandling = NullValueHandling.Ignore)]
        public double? Gravity { get; set; }

        [JsonProperty("isLandable", NullValueHandling = NullValueHandling.Ignore)]
        public bool IsLandable { get; set; }

        [JsonProperty("radius", NullValueHandling = NullValueHandling.Ignore)]
        public double? Radius { get; set; }

        [JsonProperty("rotationalPeriodTidallyLocked", NullValueHandling = NullValueHandling.Ignore)]
        public bool? RotationalPeriodTidallyLocked { get; set; }

        [JsonProperty("solidComposition", NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<string, double>? SolidComposition { get; set; }

        [JsonProperty("surfacePressure", NullValueHandling = NullValueHandling.Ignore)]
        public double? SurfacePressure { get; set; }

        [JsonProperty("terraformingState", NullValueHandling = NullValueHandling.Ignore)]
        public string? TerraformingState { get; set; }

        [JsonProperty("volcanismType", NullValueHandling = NullValueHandling.Ignore)]
        public string? VolcanismType { get; set; }

        [JsonProperty("materials", NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<string, double>? Materials { get; set; }

        [JsonProperty("signals", NullValueHandling = NullValueHandling.Ignore)]
        public BodySignals? Signals { get; set; }

        [JsonProperty("reserveLevel", NullValueHandling = NullValueHandling.Ignore)]
        public string? ReserveLevel { get; set; }

        [JsonProperty("rings", NullValueHandling = NullValueHandling.Ignore)]
        public IReadOnlyList<Ring>? Rings { get; set; }
    }

    public partial class BodySignals
    {
        [JsonProperty("genuses", NullValueHandling = NullValueHandling.Ignore)]
        public IReadOnlyList<string>? Genuses { get; set; }

        [JsonProperty("signals")]
        public Dictionary<string, uint>? Signals { get; set; }

        [JsonProperty("updateTime")]
        public DateTimeOffset UpdateTime { get; set; }
    }


    public partial class BodyTimestamps
    {
        [JsonProperty("meanAnomaly")]
        public DateTimeOffset MeanAnomaly { get; set; }

        [JsonProperty("distanceToArrival", NullValueHandling = NullValueHandling.Ignore)]
        public DateTimeOffset? DistanceToArrival { get; set; }
    }

    public partial class SpanshStation
    {
        [JsonProperty("controllingFaction")]
        public string? ControllingFaction { get; set; }

        [JsonProperty("controllingFactionState")]
        public string? ControllingFactionState { get; set; }

        [JsonProperty("distanceToArrival", NullValueHandling = NullValueHandling.Ignore)]
        public double? DistanceToArrival { get; set; }

        [JsonProperty("economies")]
        public Dictionary<string, double>? Economies { get; set; }

        [JsonProperty("government")]
        public string? Government { get; set; }

        [JsonProperty("id")]
        public ulong Id { get; set; }

        [JsonProperty("landingPads", NullValueHandling = NullValueHandling.Ignore)]
        public LandingPads? LandingPads { get; set; }

        [JsonProperty("latitude")]
        public double Latitude { get; set; }

        [JsonProperty("longitude")]
        public double Longitude { get; set; }

        [JsonProperty("market")]
        public Market? Market { get; set; }

        [JsonProperty("name")]
        public string? Name { get; set; }

        [JsonProperty("primaryEconomy")]
        public string? PrimaryEconomy { get; set; }

        [JsonProperty("services", NullValueHandling = NullValueHandling.Ignore)]
        public List<string>? Services { get; set; }

        [JsonProperty("type", NullValueHandling = NullValueHandling.Ignore)]
        public string? Type { get; set; }

        [JsonProperty("updateTime")]
        public DateTimeOffset UpdateTime { get; set; }

        [JsonProperty("outfitting", NullValueHandling = NullValueHandling.Ignore)]
        public Outfitting? Outfitting { get; set; }
    }

    public partial class LandingPads
    {
        [JsonProperty("large")]
        public long Large { get; set; }

        [JsonProperty("medium")]
        public long Medium { get; set; }

        [JsonProperty("small")]
        public long Small { get; set; }
    }

    public partial class Market
    {
        [JsonProperty("commodities")]
        public List<Commodity>? Commodities { get; set; }

        [JsonProperty("prohibitedCommodities")]
        public IReadOnlyList<string>? ProhibitedCommodities { get; set; }

        [JsonProperty("updateTime")]
        public DateTimeOffset UpdateTime { get; set; }
    }

    public partial class Commodity
    {
        [JsonProperty("buyPrice")]
        public long BuyPrice { get; set; }

        [JsonProperty("category")]
        public string? Category { get; set; }

        [JsonProperty("commodityId")]
        public long CommodityId { get; set; }

        [JsonProperty("demand")]
        public long Demand { get; set; }

        [JsonProperty("name")]
        public string? Name { get; set; }

        [JsonProperty("sellPrice")]
        public long SellPrice { get; set; }

        [JsonProperty("supply")]
        public long Supply { get; set; }

        [JsonProperty("symbol")]
        public string? Symbol { get; set; }
    }

    public partial class Outfitting
    {
        [JsonProperty("modules")]
        public IReadOnlyList<Module> Modules { get; set; } = [];

        [JsonProperty("updateTime")]
        public DateTimeOffset UpdateTime { get; set; }
    }

    public partial class Module
    {
        [JsonProperty("category")]
        public string? Category { get; set; }

        [JsonProperty("class")]
        public long Class { get; set; }

        [JsonProperty("moduleId")]
        public long ModuleId { get; set; }

        [JsonProperty("name")]
        public string? Name { get; set; }

        [JsonProperty("rating")]
        public string? Rating { get; set; }

        [JsonProperty("symbol")]
        public string? Symbol { get; set; }

        [JsonProperty("ship", NullValueHandling = NullValueHandling.Ignore)]
        public string? Ship { get; set; }
    }

    public partial class SpanshFaction
    {
        [JsonProperty("allegiance")]
        public string Allegiance { get; set; } = string.Empty;

        [JsonProperty("government")]
        public string Government { get; set; } = string.Empty;

        [JsonProperty("influence")]
        public double Influence { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; } = string.Empty;

        [JsonProperty("state")]
        public string State { get; set; } = string.Empty;

        [JsonProperty("activeStates", NullValueHandling = NullValueHandling.Ignore)]
        public IReadOnlyList<FactionState>? ActiveStates { get; set; }

        [JsonProperty("pendingStates", NullValueHandling = NullValueHandling.Ignore)]
        public IReadOnlyList<FactionState>? PendingStates { get; set; }
    }

    public struct FactionState
    {
        [JsonProperty("state")]
        public string State { get; set; }

        [JsonProperty("trend")]
        public double Trend { get; set; }
    }
}