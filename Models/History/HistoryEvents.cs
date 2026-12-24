using EliteJournalReader;
using ODEliteTracker.Localisation;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace ODEliteTracker.Models.History
{
    public sealed record HistoryEventGroup(string Name, IReadOnlyList<JournalTypeEnum> Types);

    /// <summary>The events which can be shown in the history view, their names and groups.</summary>
    public static class HistoryEvents
    {
        private static readonly Regex wordBreak = new("(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", RegexOptions.Compiled);
        private static readonly ConcurrentDictionary<JournalTypeEnum, string> names = new();

        /// <summary>Frequent events with little worth reading, hidden until the user asks for them.</summary>
        public static readonly IReadOnlyList<JournalTypeEnum> HiddenByDefault =
        [
            JournalTypeEnum.Music,
            JournalTypeEnum.ReceiveText,
            JournalTypeEnum.ShipTargeted,
            JournalTypeEnum.FuelScoop,
            JournalTypeEnum.ReservoirReplenished,
            JournalTypeEnum.ShipLocker,
        ];

        private static readonly List<HistoryEventGroup> mainGroups =
        [
            new(Loc.Later("Travel"),
            [
                JournalTypeEnum.ApproachBody, JournalTypeEnum.ApproachSettlement, JournalTypeEnum.BookDropship,
                JournalTypeEnum.BookTaxi, JournalTypeEnum.CancelDropship, JournalTypeEnum.CancelTaxi, JournalTypeEnum.CarrierJump,
                JournalTypeEnum.Docked, JournalTypeEnum.DockingCancelled, JournalTypeEnum.DockingDenied,
                JournalTypeEnum.DockingGranted, JournalTypeEnum.DockingRequested, JournalTypeEnum.DockingTimeout,
                JournalTypeEnum.FSDJump, JournalTypeEnum.FSDTarget, JournalTypeEnum.JetConeBoost, JournalTypeEnum.JetConeDamage,
                JournalTypeEnum.LeaveBody, JournalTypeEnum.Liftoff, JournalTypeEnum.Location, JournalTypeEnum.NavRoute,
                JournalTypeEnum.NavRouteClear, JournalTypeEnum.StartJump, JournalTypeEnum.SupercruiseDestinationDrop,
                JournalTypeEnum.SupercruiseEntry, JournalTypeEnum.SupercruiseExit, JournalTypeEnum.Touchdown, JournalTypeEnum.Undocked,
                JournalTypeEnum.USSDrop
            ]),
            new(Loc.Later("Exploration"),
            [
                JournalTypeEnum.BuyExplorationData, JournalTypeEnum.CodexEntry, JournalTypeEnum.DataScanned,
                JournalTypeEnum.DatalinkScan, JournalTypeEnum.DiscoveryScan, JournalTypeEnum.FSSAllBodiesFound,
                JournalTypeEnum.FSSBodySignals, JournalTypeEnum.FSSDiscoveryScan, JournalTypeEnum.FSSSignalsDiscovered,
                JournalTypeEnum.MultiSellExplorationData, JournalTypeEnum.NavBeaconScan, JournalTypeEnum.SAAScanComplete,
                JournalTypeEnum.SAASignalsFound, JournalTypeEnum.Scan, JournalTypeEnum.ScanBaryCentre, JournalTypeEnum.ScanOrganic,
                JournalTypeEnum.Screenshot, JournalTypeEnum.SellExplorationData, JournalTypeEnum.SellOrganicData
            ]),
            new(Loc.Later("Missions"),
            [
                JournalTypeEnum.CargoDepot, JournalTypeEnum.CommunityGoal, JournalTypeEnum.CommunityGoalDiscard,
                JournalTypeEnum.CommunityGoalJoin, JournalTypeEnum.CommunityGoalReward, JournalTypeEnum.MissionAbandoned,
                JournalTypeEnum.MissionAccepted, JournalTypeEnum.MissionCompleted, JournalTypeEnum.MissionFailed,
                JournalTypeEnum.MissionRedirected, JournalTypeEnum.Missions, JournalTypeEnum.Passengers
            ]),
            new(Loc.Later("Combat"),
            [
                JournalTypeEnum.Bounty, JournalTypeEnum.CapShipBond, JournalTypeEnum.CockpitBreached, JournalTypeEnum.CommitCrime,
                JournalTypeEnum.CrimeBountyPayoff, JournalTypeEnum.CrimeConfirm, JournalTypeEnum.CrimeVictim,
                JournalTypeEnum.DatalinkVoucher, JournalTypeEnum.Died, JournalTypeEnum.EscapeInterdiction,
                JournalTypeEnum.FactionKillBond, JournalTypeEnum.FighterDestroyed, JournalTypeEnum.HeatDamage,
                JournalTypeEnum.HeatWarning, JournalTypeEnum.HullDamage, JournalTypeEnum.Interdicted, JournalTypeEnum.Interdiction,
                JournalTypeEnum.PVPKill, JournalTypeEnum.PayBounties, JournalTypeEnum.PayFines, JournalTypeEnum.PayLegacyFines,
                JournalTypeEnum.RedeemVoucher, JournalTypeEnum.Resurrect, JournalTypeEnum.SelfDestruct, JournalTypeEnum.ShieldState,
                JournalTypeEnum.ShipTargeted, JournalTypeEnum.SRVDestroyed, JournalTypeEnum.Surrender, JournalTypeEnum.SystemsShutdown,
                JournalTypeEnum.UnderAttack
            ]),
            new(Loc.Later("Trade"),
            [
                JournalTypeEnum.BuyTradeData, JournalTypeEnum.Cargo, JournalTypeEnum.CargoTransfer, JournalTypeEnum.CollectCargo,
                JournalTypeEnum.EjectCargo, JournalTypeEnum.Market, JournalTypeEnum.MarketBuy, JournalTypeEnum.MarketSell,
                JournalTypeEnum.SearchAndRescue
            ]),
            new(Loc.Later("Materials"),
            [
                JournalTypeEnum.EngineerApply, JournalTypeEnum.EngineerContribution, JournalTypeEnum.EngineerCraft,
                JournalTypeEnum.EngineerLegacyConvert, JournalTypeEnum.EngineerProgress, JournalTypeEnum.MaterialCollected,
                JournalTypeEnum.MaterialDiscarded, JournalTypeEnum.MaterialDiscovered, JournalTypeEnum.MaterialTrade,
                JournalTypeEnum.Materials, JournalTypeEnum.ScientificResearch, JournalTypeEnum.Synthesis,
                JournalTypeEnum.TechnologyBroker
            ]),
            new(Loc.Later("Mining"),
            [
                JournalTypeEnum.AsteroidCracked, JournalTypeEnum.BuyDrones, JournalTypeEnum.LaunchDrone, JournalTypeEnum.MiningRefined,
                JournalTypeEnum.ProspectedAsteroid, JournalTypeEnum.SellDrones
            ]),
            new(Loc.Later("Ship"),
            [
                JournalTypeEnum.AfmuRepairs, JournalTypeEnum.BuyAmmo, JournalTypeEnum.ClearImpound, JournalTypeEnum.DockFighter,
                JournalTypeEnum.DockSRV, JournalTypeEnum.FetchRemoteModule, JournalTypeEnum.FighterRebuilt, JournalTypeEnum.FuelScoop,
                JournalTypeEnum.LaunchFighter, JournalTypeEnum.LaunchSRV, JournalTypeEnum.LaunchVessel, JournalTypeEnum.Loadout,
                JournalTypeEnum.MassModuleStore, JournalTypeEnum.ModuleBuy, JournalTypeEnum.ModuleBuyAndStore,
                JournalTypeEnum.ModuleInfo, JournalTypeEnum.ModuleRetrieve, JournalTypeEnum.ModuleSell,
                JournalTypeEnum.ModuleSellRemote, JournalTypeEnum.ModuleStore, JournalTypeEnum.ModuleSwap, JournalTypeEnum.Outfitting,
                JournalTypeEnum.RebootRepair, JournalTypeEnum.RefuelAll, JournalTypeEnum.RefuelPartial, JournalTypeEnum.Repair,
                JournalTypeEnum.RepairAll, JournalTypeEnum.RepairDrone, JournalTypeEnum.ReservoirReplenished,
                JournalTypeEnum.RestockVehicle, JournalTypeEnum.SellShipOnRebuy, JournalTypeEnum.SetUserShipName,
                JournalTypeEnum.ShipRedeemed, JournalTypeEnum.Shipyard, JournalTypeEnum.ShipyardBuy, JournalTypeEnum.ShipyardNew,
                JournalTypeEnum.ShipyardRedeem, JournalTypeEnum.ShipyardSell, JournalTypeEnum.ShipyardSwap,
                JournalTypeEnum.ShipyardTransfer, JournalTypeEnum.StoredModules, JournalTypeEnum.StoredShips,
                JournalTypeEnum.VehicleSwitch
            ]),
            new(Loc.Later("On Foot"),
            [
                JournalTypeEnum.Backpack, JournalTypeEnum.BackPack, JournalTypeEnum.BackpackChange, JournalTypeEnum.BackPackMaterials,
                JournalTypeEnum.BuyMicroResources, JournalTypeEnum.BuySuit, JournalTypeEnum.BuyWeapon, JournalTypeEnum.CollectItems,
                JournalTypeEnum.CreateSuitLoadout, JournalTypeEnum.DeleteSuitLoadout, JournalTypeEnum.Disembark,
                JournalTypeEnum.DropItems, JournalTypeEnum.DropshipDeploy, JournalTypeEnum.Embark, JournalTypeEnum.FCMaterials,
                JournalTypeEnum.HoloscreenHacked, JournalTypeEnum.LoadoutEquipModule, JournalTypeEnum.LoadoutRemoveModule,
                JournalTypeEnum.RenameSuitLoadout, JournalTypeEnum.Resupply, JournalTypeEnum.SellMicroResources,
                JournalTypeEnum.SellSuit, JournalTypeEnum.SellWeapon, JournalTypeEnum.ShipLocker, JournalTypeEnum.ShipLockerMaterials,
                JournalTypeEnum.SuitLoadout, JournalTypeEnum.SwitchSuitLoadout, JournalTypeEnum.TradeMicroResources,
                JournalTypeEnum.TransferMicroResources, JournalTypeEnum.UpgradeSuit, JournalTypeEnum.UpgradeWeapon,
                JournalTypeEnum.UseConsumable
            ]),
            new(Loc.Later("Carrier"),
            [
                JournalTypeEnum.CarrierBankTransfer, JournalTypeEnum.CarrierBuy, JournalTypeEnum.CarrierCancelDecommission,
                JournalTypeEnum.CarrierCrewServices, JournalTypeEnum.CarrierDecommission, JournalTypeEnum.CarrierDepositFuel,
                JournalTypeEnum.CarrierDockingPermission, JournalTypeEnum.CarrierFinance, JournalTypeEnum.CarrierJump,
                JournalTypeEnum.CarrierJumpCancelled, JournalTypeEnum.CarrierJumpRequest, JournalTypeEnum.CarrierLocation,
                JournalTypeEnum.CarrierModulePack, JournalTypeEnum.CarrierNameChange, JournalTypeEnum.CarrierShipPack,
                JournalTypeEnum.CarrierStats, JournalTypeEnum.CarrierTradeOrder, JournalTypeEnum.FCMaterials
            ]),
            new(Loc.Later("Colonisation"),
            [
                JournalTypeEnum.ColonisationBeaconDeployed, JournalTypeEnum.ColonisationConstructionDepot,
                JournalTypeEnum.ColonisationContribution, JournalTypeEnum.ColonisationSystemClaim,
                JournalTypeEnum.ColonisationSystemClaimRelease
            ]),
            new(Loc.Later("Powerplay"),
            [
                JournalTypeEnum.DeliverPowerMicroResources, JournalTypeEnum.Powerplay, JournalTypeEnum.PowerplayCollect,
                JournalTypeEnum.PowerplayDefect, JournalTypeEnum.PowerplayDeliver, JournalTypeEnum.PowerplayFastTrack,
                JournalTypeEnum.PowerplayJoin, JournalTypeEnum.PowerplayLeave, JournalTypeEnum.PowerplayMerits,
                JournalTypeEnum.PowerplayRank, JournalTypeEnum.PowerplaySalary, JournalTypeEnum.PowerplayVote,
                JournalTypeEnum.PowerplayVoucher, JournalTypeEnum.RequestPowerMicroResources
            ]),
            new(Loc.Later("Social"),
            [
                JournalTypeEnum.AppliedToSquadron, JournalTypeEnum.CancelledSquadronApplication, JournalTypeEnum.ChangeCrewRole, JournalTypeEnum.CrewAssign,
                JournalTypeEnum.CrewFire, JournalTypeEnum.CrewHire, JournalTypeEnum.CrewLaunchFighter, JournalTypeEnum.CrewMemberJoins,
                JournalTypeEnum.CrewMemberQuits, JournalTypeEnum.CrewMemberRoleChange, JournalTypeEnum.DisbandedSquadron,
                JournalTypeEnum.EndCrewSession, JournalTypeEnum.Friends, JournalTypeEnum.InvitedToSquadron, JournalTypeEnum.JoinACrew,
                JournalTypeEnum.JoinedSquadron, JournalTypeEnum.KickCrewMember, JournalTypeEnum.KickedFromSquadron,
                JournalTypeEnum.LeftSquadron, JournalTypeEnum.NpcCrewPaidWage, JournalTypeEnum.NpcCrewRank, JournalTypeEnum.QuitACrew,
                JournalTypeEnum.ReceiveText, JournalTypeEnum.SendText, JournalTypeEnum.SharedBookmarkToSquadron,
                JournalTypeEnum.SquadronApplicationApproved, JournalTypeEnum.SquadronApplicationRejected,
                JournalTypeEnum.SquadronCreated, JournalTypeEnum.SquadronDemotion, JournalTypeEnum.SquadronPromotion,
                JournalTypeEnum.SquadronStartup, JournalTypeEnum.WingAdd, JournalTypeEnum.WingInvite, JournalTypeEnum.WingJoin,
                JournalTypeEnum.WingLeave, JournalTypeEnum.WonATrophyForSquadron
            ]),
        ];

        /// <summary>
        /// Every event except the single FSS signals, the journal parser merges those into FSSSignalsDiscovered.
        /// </summary>
        public static IReadOnlyList<JournalTypeEnum> All { get; } =
            [.. Enum.GetValues<JournalTypeEnum>()
                    .Where(x => x is not JournalTypeEnum.Unknown and not JournalTypeEnum.FSSSignalDiscovered)
                    .OrderBy(GetName, StringComparer.CurrentCultureIgnoreCase)];

        /// <summary>An event can be in more than one group. Those in none go in Other.</summary>
        public static IReadOnlyList<HistoryEventGroup> Groups =>
            [.. mainGroups.Select(x => x with { Name = Loc.Get(x.Name) }), new(Loc.Get("Other"), [.. All.Except(mainGroups.SelectMany(x => x.Types))])];

        public static string GetName(JournalTypeEnum type)
            => names.GetOrAdd(type, static x => wordBreak.Replace(x.ToString(), " "));
    }
}
