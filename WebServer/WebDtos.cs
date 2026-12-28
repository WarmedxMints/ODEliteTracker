using ODEliteTracker.Models.CommanderLogs;
using ODEliteTracker.Models.Exploration.Statistics;

namespace ODEliteTracker.WebServer
{
    // Plain read-only snapshots. Built on the UI thread, then serialised on the web thread.

    public sealed record StatusDto(string Version, string? StatusText, bool IsLive, DateTime ServerTimeUtc);

    // ---------- Massacre ----------
    public sealed record MassacreMissionDto(ulong Id, string Target, string TargetType, int KillCount, int Kills, int Reward, bool Wing, DateTime Expiry, string OriginSystem, string OriginStation, string State);
    public sealed record MassacreStackDto(string Issuer, string TargetFaction, string TargetSystem, int ActiveMissions, long Reward, int KillCount, int KillsRemaining, int KillDifference, List<MassacreMissionDto> Missions);
    public sealed record MassacreFactionDto(string TargetFaction, string TargetSystem, int ActiveMissions, long Reward, int MaxKillsRemaining);
    public sealed record MassacreDto(List<MassacreStackDto> Stacks, List<MassacreFactionDto> Factions, long TotalReward, int TotalActiveMissions);

    // ---------- Trade ----------
    public sealed record TradeMissionDto(ulong Id, string Type, string Commodity, int Count, int Collected, int Delivered, int Reward, bool Wing, DateTime Expiry, string OriginSystem, string OriginStation, string DestinationSystem, string? DestinationStation, bool ReadyToTurnIn, string State);
    public sealed record TradeCommodityDto(string Commodity, int Missions, int Count, int Delivered, int Remaining, long Value, long CreditsPerTon);
    public sealed record TradeStationDto(string System, string Station, int ActiveMissions, long Reward, List<TradeMissionDto> Missions);
    public sealed record TradeDto(List<TradeCommodityDto> Commodities, List<TradeStationDto> Stations, List<TradeMissionDto> Completed, long TotalReward);

    // ---------- Colonisation ----------
    public sealed record ColonisationResourceDto(string Name, string Category, int Required, int Provided, int Remaining, int Payment);
    public sealed record ColonisationDepotDto(ulong MarketId, string System, string Station, double Progress, bool Complete, bool Failed, bool Inactive, bool InShoppingList, int RemainingTonnage, List<ColonisationResourceDto> Resources);
    public sealed record ColonisationDto(List<ColonisationDepotDto> Depots, List<ColonisationResourceDto> ShoppingList);

    // ---------- BGS ----------
    public sealed record BgsTickDto(string Id, string Time, string LocalTime, bool Manual);
    public sealed record BgsFactionDto(string Name, string State, string Government, string Influence, string InfPlus, string Bounties, string Bonds, string MissionsFailed, string Murders, string Cartography, long SalesValue, long SalesCount, long PurchasesValue, long PurchasesCount, int SearchAndRescue, int Wars, bool HasData, bool Squadron);
    public sealed record BgsSystemDto(string Name, ulong Address, string Population, string ControllingFaction, string? Security, string Allegiance, string Power, bool HasData, bool HasConflict, int ConflictCount, bool IsCurrent, bool Included, List<BgsFactionDto> Factions);
    public sealed record BgsDto(List<BgsTickDto> Ticks, string? SelectedTick, List<BgsSystemDto> Systems);

    // ---------- Exploration ----------
    // Status / WasMapped / HighValueExo / Unconfirmed / KnownToApi drive the row colours, matching the app's exploration grids.
    public sealed record OrganicDto(string Genus, string Species, string Variant, bool VariantConfirmed, string Range, string Stage, string State, long Value, bool Unconfirmed);
    public sealed record BodyDto(string Name, double DistanceLs, long Value, string State, string Kind, int Bio, int Geo, string BioValueRange, string Status, bool WasMapped, bool HighValueExo, List<OrganicDto> Organics);
    public sealed record ExplorationSystemDto(string Name, ulong Address, int UnsoldBodies, long CartoValue, long ExoValue, bool KnownToApi, List<BodyDto> Bodies);
    public sealed record ExplorationDto(long CartoTotal, long CarrierCartoTotal, long ExoTotal, ExplorationSystemDto? Current, List<ExplorationSystemDto> Unsold);

    // ---------- Commander logs ----------
    public sealed record SessionDto(string Summary, IReadOnlyList<StatisticTile> Tiles, IReadOnlyList<SessionKillRow> Kills, IReadOnlyList<SessionThargoidRow> Thargoids, IReadOnlyList<SessionTradeRow> Trades, IReadOnlyList<LogGroup> Groups);
    /// <param name="Time">When the game wrote them, or null if it never has.</param>
    public sealed record StatisticsDto(DateTime? Time, IReadOnlyList<LogGroup> Groups);
}
