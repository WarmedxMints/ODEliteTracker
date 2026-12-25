using ODEliteTracker.Localisation;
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

    /// <summary>A commander entering the game.</summary>
    /// <param name="Session">What the names of its journal files start with.</param>
    /// <param name="Ended">When the session did.</param>
    public sealed record SessionLogin(string Session, DateTime Time, DateTime Ended, string EventData);

    /// <summary>A session that can be chosen to see what was done in it.</summary>
    public sealed class SessionHistoryRow : LogRow
    {
        /// <summary>What the names of its journal files start with.</summary>
        public required string Session { get; init; }
        public required TimeSpan Length { get; init; }
        public required string Ship { get; init; }
        public required string Mode { get; init; }

        public string DisplayTime => GetDisplayTime(Time);
        public string GameTime => GetGameTime(Time);
        public string DisplayLength => GetDisplayLength(Length);

        public static string GetDisplayLength(TimeSpan length) => Loc.Format($"{(int)length.TotalHours}h {length.Minutes:00}m");

        // The long date is there for the name of a month
        public override bool Matches(string search) => Contains(DisplayTime, search) || Contains(Time.ToLocalTime().ToString("D"), search) || Contains(Ship, search) || Contains(Mode, search);
    }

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
