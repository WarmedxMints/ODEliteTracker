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