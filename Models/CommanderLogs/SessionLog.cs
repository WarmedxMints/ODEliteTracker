using ODEliteTracker.Models.Exploration.Statistics;

namespace ODEliteTracker.Models.CommanderLogs
{
    /// <summary>Kills of one kind of ship, or one rank of it.</summary>
    /// <param name="Target">The ship, which is also the name unless this is a rank of it.</param>
    public sealed record SessionKillRow(string Target, string Name, bool IsChild, int Npcs, int Players, long Reward)
    {
        public int Total => Npcs + Players;
    }

    public sealed record SessionThargoidRow(string Name, int Kills, long Reward);

    /// <summary>What was bought and sold of one commodity at one market.</summary>
    public sealed record SessionTradeRow(ulong MarketId, string Commodity, string Station, string SystemName, long Bought, long Spent, long Sold, long Earned, long Profit);

    /// <summary>What a commander has done since starting the game.</summary>
    public sealed class SessionLog
    {
        public required string Summary { get; init; }
        public required IReadOnlyList<StatisticTile> Tiles { get; init; }
        public required IReadOnlyList<SessionKillRow> Kills { get; init; }
        public required IReadOnlyList<SessionThargoidRow> Thargoids { get; init; }
        public required IReadOnlyList<SessionTradeRow> Trades { get; init; }
        public required IReadOnlyList<LogGroup> Groups { get; init; }
    }
}
