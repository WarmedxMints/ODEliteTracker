using ODEliteTracker.Models.Colonisation.Builds;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODMVVM.Colonisation;

namespace ODEliteTracker.Models.Colonisation.Planner
{
    public sealed record ColonyAssetInfo(ColonisationBuild Build, AssetStats Stats, ColonyAsset Asset)
    {
        public string Name => Asset.Name;

        /// <summary>The primary port needs different amounts of materials.</summary>
        public ColonisationBuild GetMaterialsBuild(bool isPrimary)
        {
            return !isPrimary ? Build : Build switch
            {
                ColonisationBuild.Outpost => ColonisationBuild.OutpostP,
                ColonisationBuild.Starport_T2 => ColonisationBuild.Starport_T2P,
                ColonisationBuild.Starport_T3 => ColonisationBuild.Starport_T3P,
                ColonisationBuild.Dodec => ColonisationBuild.DodecP,
                _ => Build,
            };
        }
    }

    /// <summary>The build stats in the form the planner uses.</summary>
    public static class ColonyAssetCatalogue
    {
        private static readonly Dictionary<ColonisationBuild, string> required = new()
        {
            [ColonisationBuild.MilitaryInstallation] = "Military Settlement",
            [ColonisationBuild.SecurityStation] = "Relay Installation",
            [ColonisationBuild.ResearchStation] = "Research Bio Settlement",
            [ColonisationBuild.TouristInstallation] = "Tourist Settlement",
            [ColonisationBuild.SettlementTourismSmall] = "Satellite Installation",
            [ColonisationBuild.SettlementTourismMedium] = "Satellite Installation",
            [ColonisationBuild.SettlementTourismLarge] = "Satellite Installation",
            [ColonisationBuild.HubExtraction] = "Mining Settlement",
            [ColonisationBuild.HubCivilian] = "Agriculture Settlement",
            [ColonisationBuild.HubExploration] = "Communication Installation",
            [ColonisationBuild.HubOutpost] = "Space Farm Installation",
            [ColonisationBuild.HubMilitary] = "Military Installation",
            [ColonisationBuild.HubIndustrial] = "Mining Installation",
        };

        public static IReadOnlyList<ColonyAssetInfo> All { get; } = CreateAll();

        /// <param name="type">Some builds, such as outposts, come in several types with the same materials.</param>
        public static ColonyAssetInfo? Find(ColonisationBuild build, string? type = null)
        {
            build = WithoutPrimary(build);
            return All.FirstOrDefault(x => x.Build == build && x.Name == type) ?? All.FirstOrDefault(x => x.Build == build);
        }

        public static ColonisationBuild WithoutPrimary(ColonisationBuild build)
        {
            return build switch
            {
                ColonisationBuild.OutpostP => ColonisationBuild.Outpost,
                ColonisationBuild.Starport_T2P => ColonisationBuild.Starport_T2,
                ColonisationBuild.Starport_T3P => ColonisationBuild.Starport_T3,
                ColonisationBuild.DodecP => ColonisationBuild.Dodec,
                _ => build,
            };
        }

        private static List<ColonyAssetInfo> CreateAll()
        {
            return [.. Enum.GetValues<ColonisationBuild>()
                           .Where(x => x != ColonisationBuild.Unknown && WithoutPrimary(x) == x)
                           .SelectMany(x => ColonisationAssetStats.GetAssestStats(x), (build, stats) => new ColonyAssetInfo(build, stats, Create(build, stats)))];
        }

        private static ColonyAsset Create(ColonisationBuild build, AssetStats stats)
        {
            // What systems with each and little else have levelled off at. Other builds add some, up to 1.5 billion with a hundred
            var (earthLike, waterWorld) = build switch
            {
                ColonisationBuild.Dodec => (7_000_000_000, 4_200_000_000),
                ColonisationBuild.Starport_T3 => (3_000_000_000, 1_800_000_000),
                _ => (0L, 0L),
            };

            return new()
            {
                Name = stats.Type,
                // Any size of a settlement will do when something asks for one
                Group = stats.Type.Split(" [")[0],
                Kind = stats.FilterType switch
                {
                    AssetFilter.SpaceOutpost => ColonyAssetKind.Outpost,
                    AssetFilter.Starport => ColonyAssetKind.Starport,
                    AssetFilter.SurfaceOutpost => ColonyAssetKind.SurfacePort,
                    AssetFilter.Settlement => ColonyAssetKind.Settlement,
                    AssetFilter.Hub => ColonyAssetKind.Hub,
                    _ => ColonyAssetKind.Installation,
                },
                Tier = stats.Tier,
                Cost = stats.PointCost,
                CostType = GetPointType(stats.CostTier),
                Gain = stats.PointGain,
                GainType = GetPointType(stats.GainTier),
                UsesBodyEconomies = stats.Economy == AssetEconomy.Colony,
                Economy = stats.Economy switch
                {
                    AssetEconomy.Agriculture => ColonyEconomy.Agriculture,
                    AssetEconomy.Extraction => ColonyEconomy.Extraction,
                    AssetEconomy.Industrial => ColonyEconomy.Industrial,
                    AssetEconomy.HighTech => ColonyEconomy.HighTech,
                    AssetEconomy.Military => ColonyEconomy.Military,
                    AssetEconomy.Refinery => ColonyEconomy.Refinery,
                    AssetEconomy.Service => ColonyEconomy.Contraband,
                    AssetEconomy.Tourism => ColonyEconomy.Tourism,
                    _ => null,
                },
                Stats = new(stats.Security, stats.Wealth, stats.TechLevel, stats.StandardOfLiving, stats.Development, stats.Score),
                Requires = required.GetValueOrDefault(build),
                // The only starport that isn't a colony one
                NeedsRings = stats.FilterType == AssetFilter.Starport && stats.Economy == AssetEconomy.Extraction,
                EarthLikePopulation = earthLike,
                WaterWorldPopulation = waterWorld,
            };
        }

        private static ColonyPointType GetPointType(PointTier tier)
        {
            return tier switch
            {
                PointTier.Tier2 => ColonyPointType.Tier2,
                PointTier.Tier3 => ColonyPointType.Tier3,
                _ => ColonyPointType.None,
            };
        }
    }
}
