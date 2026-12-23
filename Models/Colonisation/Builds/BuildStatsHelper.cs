using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using System.Diagnostics.CodeAnalysis;

namespace ODEliteTracker.Models.Colonisation.Builds
{
    public sealed class BuildStatsHelper
    {
        private readonly Dictionary<ColonisationBuild, BuildStats> buildStats;

        public BuildStatsHelper()
        {
            var buildStatsClasses = AppDomain
                          .CurrentDomain
                          .GetAssemblies()
                          .SelectMany(assembly => assembly.GetTypes())
                          .Where(type => typeof(BuildStats)
                          .IsAssignableFrom(type))
                          .Where(type => !(type.IsAbstract || type.IsGenericTypeDefinition || type.IsInterface)); ;
            var instances = buildStatsClasses.Select(x => Activator.CreateInstance(x) as BuildStats);

            buildStats = [];

            foreach (var buildStatsClass in instances)
            {
                if (buildStatsClass == null)
                    continue;

                buildStats.TryAdd(buildStatsClass.BuildType, buildStatsClass);
            }
        }

        /// <summary>
        /// Every commodity any build needs, in the lowercase journal form used by MarketSell and CargoTransfer
        /// (for example "$steel_name;" becomes "steel")
        /// </summary>
        internal HashSet<string> GetConstructionCommodities()
        {
            return buildStats.Values
                             .SelectMany(build => build.Stats.Keys)
                             .Select(fdevName => fdevName.Trim('$', ';').Replace("_name", string.Empty, StringComparison.Ordinal))
                             .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        internal ColonisationBuild GetBuildType(List<ConstructionResource> resources)
        {
            foreach (var build in buildStats)
            {
                if (build.Value.Contains(resources))
                    return build.Key;
            }

            return ColonisationBuild.Unknown;
        }

        /// <summary>
        /// Also finds depots from before November 2025, when the amounts were a few percent different for each one
        /// </summary>
        internal ColonisationBuild FindBuildType(List<ConstructionResource> resources)
        {
            const double maxDifference = 0.12;

            if (resources.Count == 0)
                return ColonisationBuild.Unknown;

            if (GetBuildType(resources) is var exact && exact != ColonisationBuild.Unknown)
                return exact;

            var closest = buildStats.Where(x => x.Value.Stats.Count == resources.Count && resources.All(y => x.Value.Stats.ContainsKey(y.FDEVName)))
                                    .Select(x => (x.Key, Difference: resources.Average(y => Math.Abs((y.RequiredAmount / (double)Math.Max(x.Value.Stats[y.FDEVName], 1)) - 1))))
                                    .OrderBy(x => x.Difference)
                                    .FirstOrDefault((ColonisationBuild.Unknown, 0));

            return closest.Difference <= maxDifference ? closest.Key : ColonisationBuild.Unknown;
        }

        internal bool TryGetBuild(ColonisationBuild build, [MaybeNullWhen(false)] out BuildStats stats)
        {
            if (buildStats.TryGetValue(build, out var buildStat))
            {
                stats = buildStat;
                return true;
            }
            stats = default;
            return false;
        }
    }
}