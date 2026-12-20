namespace ODEliteTracker.Models.Engineering
{
    /// <summary>A suit or weapon the commander has.</summary>
    /// <param name="Gear">Journal name, without the class.</param>
    /// <param name="Modifications">Journal names, as of the last time the game listed them.</param>
    public sealed record OwnedFootGear(long Id, string Gear, int Grade, IReadOnlyList<string> Modifications);

    /// <param name="GearIds">The suit and its weapons.</param>
    public sealed record FootLoadout(long Id, string Name, long SuitId, IReadOnlyList<long> GearIds);
}
