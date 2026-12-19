namespace ODEliteTracker.Models.Engineering
{
    /// <summary>How far a commander has got with an engineer, named as in the journal.</summary>
    public enum EngineerProgress
    {
        Unknown,
        Barred,
        Known,
        Invited,
        Acquainted,
        Unlocked
    }

    /// <summary>A commander's standing with a ship or on foot engineer.</summary>
    /// <param name="Rank">The highest grade they will do, 0 until unlocked and for on foot engineers.</param>
    /// <param name="RankProgress">Percentage towards the next rank.</param>
    public sealed record EngineerStanding(long Id, string Name, EngineerProgress Progress, int Rank, int RankProgress)
    {
        public bool IsUnlocked => Progress == EngineerProgress.Unlocked;
    }
}
