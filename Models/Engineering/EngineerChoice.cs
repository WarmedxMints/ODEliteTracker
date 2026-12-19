using ODMVVM.Helpers.Engineering;

namespace ODEliteTracker.Models.Engineering
{
    /// <summary>The best engineer the commander has for a modification.</summary>
    /// <param name="Engineer">Null if none of the engineers who can do it are unlocked.</param>
    /// <param name="Rank">0 if none are unlocked.</param>
    public sealed record EngineerChoice(Engineer? Engineer, int Rank)
    {
        /// <param name="getStanding">Finds the commander's standing with an engineer by name.</param>
        public static EngineerChoice Find(EngineeringModule module, int grade, Func<string, EngineerStanding?> getStanding) =>
            EngineeringRecipes.EngineersFor(module, grade)
                              .Select(x => (Engineer: x, Standing: getStanding(x.Name)))
                              .Where(x => x.Standing is { IsUnlocked: true })
                              .OrderByDescending(x => x.Standing!.Rank)
                              .ThenByDescending(x => x.Standing!.RankProgress)
                              .Select(x => new EngineerChoice(x.Engineer, x.Standing!.Rank))
                              .FirstOrDefault() ?? new(null, 0);
    }
}
