using System.ComponentModel;

namespace ODEliteTracker.Models
{
    public enum JournalLogAge
    {
        [Description("Load All")]
        All = 0,
        [Description("< 7 Days")]
        SevenDays,
        [Description("< 30 Days")]
        ThirtyDays,
        [Description("< 60 Days")]
        SixtyDays,
        [Description("< 180 Days")]
        OneHundredEightyDays,
        [Description("< One Year")]
        OneYear,
        [Description("< Two Years")]
        TwoYears,
        [Description("< Three Years")]
        ThreeYears,
        [Description("< Four Years")]
        FourYears,
        [Description("< Five Years")]
        FiveYears,
        [Description("< Six Years")]
        SixYears,
        [Description("< Seven Years")]
        SevenYears,
        [Description("< Eight Years")]
        EightYears,
    }

    public enum CommoditySorting
    {
        [Description("Show All")]
        ShowAll,
        Name,
        Category,
        Remaining
    }

    public enum CarrierCommoditySorting
    {
        Name,
        Category,
    }

    public enum TradeMissionType
    {
        SourceAndReturn,
        Mining,
        Delivery
    }

    public enum VoucherType
    {
        Unknown,
        Bounty,
        Codex,
        CombatBond,
        Scannable,
        Settlement,
        Trade,
    }

    public enum TransactionType
    {
        Purchase,
        Sale
    }

    public enum ConflictStatus
    {
        Active,
        Pending,
        Concluded
    }

    public enum FactionConflictStatus
    {
        Winning,
        Losing,
        Draw
    }

    public enum ConflictType
    {
        None,
        LowSpaceCZ,
        MediumSpaceCZ,
        HighSpaceCZ,
        LowGroundCZ,
        MediumGroundCZ,
        HighGroundCZ
    }

    public enum MissionSorting
    {
        [Description("Accepted Order")]
        AcceptedOrder,
        [Description("Origin System")]
        System,
        [Description("Origin Station")]
        Station,
        [Description("Issuing Faction")]
        Faction,
        [Description("Target Faction")]
        Target,
        [Description("Total Kills")]
        Kills,
        [Description("Reward")]
        Reward,
        [Description("Expiry Time")]
        Expiry,
        [Description("Wing Mission")]
        Wing
    }

    public enum MassacreStackSorting
    {
        [Description("Issuing Faction")]
        IssuingFaction,
        [Description("Target Faction")]
        TargetFaction,
        [Description("Reward")]
        Reward,
        [Description("Total Kills")]
        Kills,
        [Description("Remaining Kills")]
        Remaining,
        [Description("Kills Difference")]
        Difference,
        [Description("Mission Count")]
        MissionCount
    }

    public enum LandingPadSize
    {
        None,
        Small,
        Medium,
        Large
    }

    public enum SpanshRouteTypeComboBox
    {
        [Description("Road To Riches")]
        RoadToRiches = 0,
        [Description("Fleet Carrier Route")]
        FleetCarrier,
        [Description("Neutron Plotter")]
        NeutronRoute,
        [Description("Galaxy Plotter")]
        GalaxyPlotter,
        [Description("World Type Route")]
        WorldTypeRoute,
        [Description("Tourist Route")]
        TouristRoute,
        [Description("Exobiology Route")]
        Exobiology,
        [Description("Colonisation Plotter")]
        Colonisation = 8,
        [Description("Trade Planner")]
        TradePlanner = 10
    }

    public enum SystemWebSite
    {
        Inara,
        Spansh,
        RavenColonial
    }

    public enum ShipyardWebSite
    {
        EDSY,
        Coriolis
    }

    public enum Jumponium
    {
        None,
        Basic,
        Standard,
        Premium
    }

    public enum PlanetImage
    {
        None,
        Default,
        Planet,
        Earth,
        Water,
        Gas,
    }

    public enum DiscoveryStatus
    {
        Discovered,
        UnDiscovered,
        WorthMapping,
        MappedByUser,
        MappedAndSold,
        Notable
    }

    public enum ExplorationViewMode
    {
        Single,
        HorizontalSplit,
        VerticalSplit,
        ThreeWayHorizontalVertical,
        ThreeWayVerticalHorizontal,
        Fourway,
        ThreeWayHorizontal,
        FourWayHorizontal
    }

    public enum ExplorationControl
    {
        [Description("Select View")]
        None,
        [Description("Current System")]
        CurrentSystem,
        Route,
        [Description("Route (Basic)")]
        RouteMinimal,
        [Description("Detailed Body Info")]
        BodyInfo,
        [Description("Exobiology")]
        ExoView,
        [Description("Current System Tree View")]
        TreeView,
        [Description("Body Info")]
        MiniBodyInfo
    }

    public enum DataState
    {
        Unsold,
        Lost,
        [Description("Sold FSS")]
        SoldFSS,
        [Description("Sold DSS")]
        SoldDSS,
    }

    public enum Temperature
    {
        Kelvin,
        Celsius,
        Fahrenheit
    }

    public enum Pressure
    {
        Pascal,
        Atmosphere,
        Psi
    }

    public enum Distance
    {
        Kilometres,
        Miles
    }

    [Flags]
    public enum BodyInfoDisplay
    {
        None = 0,
        BodyId = 1 << 0,
        AtmosphereType = 1 << 1,
        SurfaceTemp = 1 << 2,
        SurfacePressure = 1 << 3,
        GeoSignals = 1 << 4,
        BioSignals = 1 << 5,
        Unmapped = 1 << 6,
        WasDiscovered = 1 << 7,
        Terraformable = 1 << 8,
        HasRings = 1 << 9,
        SurfaceGravity = 1 << 10,
        Footfall = 1 << 11,
        MiningLocations = 1 << 12,
        BodyIcon = 1 << 13,
        Distance = 1 << 14,
        Value = 1 << 15,
        BodyType = 1 << 16,
        All = ~(-1 << 17)
    }

    public enum BodySortCategory
    {
        [Description("Worth Mapping/Value")]
        WorthMappingValue,
        [Description("Worth Mapping/Distance")]
        WorthMappingDistance,
        [Description("Worth Mapping/BodyID")]
        WorthMappingBodyID,
        [Description("Mapped Value")]
        Value,
        [Description("Surface Gravity")]
        Gravity,
        [Description("Distance From Arrival")]
        Distance,
        [Description("Body Type")]
        Type,
        [Description("Body Name")]
        Name,
        [Description("Body ID")]
        BodyId,
        [Description("Biological Signals")]
        BioSignals,
        [Description("Geological Signals")]
        GeoSignals,
        [Description("Mining Signals")]
        MiningSignals,
        [Description("No Sorting")]
        None
    }

    public enum BodyFilterOptions
    {
        None = 0,
        NonBodies = 1 << 0,
        ApiBodies = 1 << 1,
        Stars = 1 << 2,
        MetalRichBody = 1 << 3,
        HighMetalContentBody = 1 << 4,
        RockyBody = 1 << 5,
        IcyBody = 1 << 6,
        RockyIceBody = 1 << 7,
        EarthlikeBody = 1 << 8,
        WaterWorld = 1 << 9,
        WaterGiant = 1 << 10,
        GasGiants = 1 << 11,
    }

    [Flags]
    public enum BodyNotification
    {
        None = 0,
        LandableTerraformable = 1 << 0,
        LandableWithRings = 1 << 1,
        LandableHighGravity = 1 << 2,
        LandableLargeRadius = 1 << 3,
        SmallPlanet = 1 << 4,
        HighEccentricity = 1 << 5,
        NestedMoon = 1 << 6,
        FastRotation = 1 << 7,
        FastOrbit = 1 << 8,
        WideRings = 1 << 9,
        DiverseLife = 1 << 10,
        ShepherdMoon = 1 << 11,
        BioSignals = 1 << 12,
        GeoSignals = 1 << 13,
        LargeRocky = 1 << 14,
        WorthMapping = 1 << 15,
        MiningSignals = 1 << 16,
        GreenGasGiant = 1 << 17,
        All = ~(-1 << 18)
    }

    public enum AutoCopyMode
    {
        [Description("Do Not Copy")]
        None,
        [Description("On Arrival In System")]
        Arrive,
        [Description("On Opening Galaxy Map")]
        GalaxyMap
    }

    public enum ExplorationSelectedTab
    {
        Exploration,
        CartoData,
        CartoSettings,
        ExoData,
        ExoOptions,
        BookmarkManager,
        BoxelMap2D,
        Statistics
    }

    public enum OrganicScanState
    {
        Unavailable = -1,
        None = 0,
        /// <summary>The commander says they have found it, but the journals don't have it</summary>
        Marked = 1,
        Discovered = 2,
        Analysed = 3,
        Sold = 4
    }

    public enum CodexEntryHistory
    {
        Regional,
        Global
    }

    public enum ScanNotificationState
    {
        TooClose,
        FarEnough
    }

    public enum ExoNotificationOptions
    {
        None = 0,
        ValuableBioPlanet = 1 << 0,
        NewBioCodexEntry = 1 << 1,
        NewBioSpecies = 1 << 2,
        Distance = 1 << 3,
        BioScanned = 1 << 4,
        All = ValuableBioPlanet | NewBioCodexEntry | NewBioSpecies | Distance | BioScanned,
    }

    public enum BoxelStarFilterMode
    {
        All,
        Unvisited,
        Visited,
        Undiscovered
    }

    public enum BoxelStarSortMode
    {
        Index,
        Distance
    }

    public enum BoxelHeatmapMode
    {
        None,
        [Description("Star Density")]
        StarDensity,
        [Description("Survey Completion")]
        SurveyCompletion,
        [Description("Unvisited Yield")]
        UnvisitedYield
    }

    public enum BoxelAutoCopyMode
    {
        Unvisited,
        Undiscovered,
        Both
    }
}