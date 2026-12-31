using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Database;
using ODEliteTracker.Extensions;
using ODEliteTracker.Helpers;
using ODEliteTracker.Managers;
using ODEliteTracker.Models;
using ODEliteTracker.Models.BGS;
using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.EventArgs;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Market;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Models.Ship;
using ODEliteTracker.Models.Spansh;
using ODEliteTracker.Notifications;
using ODEliteTracker.Notifications.ScanNotification;
using ODEliteTracker.Services;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;
using ODMVVM.Helpers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows;
using Station = ODEliteTracker.Models.Galaxy.Station;

namespace ODEliteTracker.Stores
{
    /// <param name="IsLandingSite">For a place to land at, and not something that is there.</param>
    public sealed record RadarVehiclePin(double Latitude, double Longitude, string Label, bool IsLandingSite = false);

    public sealed partial class SharedDataStore : LogProcessorBase, IWatchStatus
    {
        public SharedDataStore(IManageJournalEvents journalManager,
                               NotificationService notificationService,
                               IODDatabaseProvider databaseProvider,
                               SettingsStore settings,
                               StationMarketController marketController,
                               SpanshClient spanshClient,
                               ExplorationCodexStore codexStore)
        {
            this.journalManager = journalManager;
            this.notificationService = notificationService;
            this.databaseProvider = (ODEliteTrackerDatabaseProvider)databaseProvider;
            this.settings = settings;
            this.marketController = marketController;
            this.spanshClient = spanshClient;
            this.codexStore = codexStore;
            this.journalManager.RegisterLogProcessor(this);

            bountiesManager = new(databaseProvider);
            materialTraderService = new();
            ((JournalManager)this.journalManager).OnStatusFileUpdate += JournalManager_OnStatusFileUpdate;
        }

        #region Private fields
        private double longitude;
        private double latitude;
        private long _nomadId = 0;
        private readonly IManageJournalEvents journalManager;
        private readonly NotificationService notificationService;
        private readonly ODEliteTrackerDatabaseProvider databaseProvider;
        private readonly SettingsStore settings;
        private readonly StationMarketController marketController;
        private readonly SpanshClient spanshClient;
        private readonly ExplorationCodexStore codexStore;
        private readonly Dictionary<string, FactionData> factions = [];
        private readonly ConcurrentDictionary<ulong, StarSystem> systems = [];
        private bool odyssey;
        private string? commanderPower;
        /// <summary>The power that the commander is pledged to. Null if there isn't one.</summary>
        public string? CommanderPower => commanderPower;
        private readonly BountiesManager bountiesManager;
        private readonly MaterialTraderService materialTraderService;
        //The views read this while the journals add to it. The lists are replaced and never changed
        private readonly ConcurrentDictionary<ODMVVM.Helpers.Commodity, IReadOnlyList<CommodityPurchase>> marketPurchases = [];
        private Station? currentStation;
        private DockingRequestedEvent.DockingRequestedEventArgs? lastDockingRequest;
        private readonly Dictionary<ColonisationBuild, int> colonisationWishList = [];
        private int currentCommanderId = -1;
        private readonly Dictionary<string, string> stationTypes = new(StringComparer.InvariantCultureIgnoreCase);
        private readonly ConcurrentDictionary<string, string> carrierNames = new(StringComparer.InvariantCultureIgnoreCase);
        private readonly Dictionary<ulong, string> carrierNamesByMarketID = [];
        //Views list the ships while journal events change them
        private readonly ConcurrentDictionary<int, ShipInfo> commandersShips = [];
        private List<StarSystem> currentRoute = [];
        private bool inMainGame = true;
        private readonly CrewTracker crew = new();
        private bool onFoot;
        private readonly Dictionary<ulong, string> ignoredCartoSystems = [];
        private readonly ConcurrentDictionary<ulong, DateTime> _visitTimestamps = [];
        #endregion

        #region Public Properties
        public SpanshBoxelLruCache SpanshBoxelCache { get; } = new(maxEntries: 2000);
        public IReadOnlyDictionary<ulong, DateTime> VisitTimestamps => _visitTimestamps;
        public override string StoreName => "Shared Data";
        private static readonly Dictionary<JournalTypeEnum, bool> _eventsToParse = new()
            {
                { JournalTypeEnum.Fileheader, true  },
                { JournalTypeEnum.LoadGame, true  },
                { JournalTypeEnum.GameModeChange, true },
                { JournalTypeEnum.ApproachBody, true},
                { JournalTypeEnum.Bounty, true },
                { JournalTypeEnum.CodexEntry, true },
                { JournalTypeEnum.Cargo, false },
                { JournalTypeEnum.CarrierJump, true},
                { JournalTypeEnum.Commander, true },
                { JournalTypeEnum.CommitCrime, false },
                { JournalTypeEnum.Died, true },
                { JournalTypeEnum.Docked, true},
                { JournalTypeEnum.DockingCancelled, false },
                { JournalTypeEnum.DockingDenied, false },
                { JournalTypeEnum.DockingGranted, false },
                { JournalTypeEnum.DockingRequested, false },
                { JournalTypeEnum.DockingTimeout, false },
                { JournalTypeEnum.DockSRV, true },
                { JournalTypeEnum.Disembark, true },
                { JournalTypeEnum.Embark, true },
                { JournalTypeEnum.EngineerCraft, true },
                { JournalTypeEnum.FSDJump, true},
                { JournalTypeEnum.FSDTarget, false },
                { JournalTypeEnum.FSSAllBodiesFound, true },
                { JournalTypeEnum.FSSBodySignals, true },
                { JournalTypeEnum.FSSDiscoveryScan, true },
                { JournalTypeEnum.FSSSignalDiscovered, true },
                { JournalTypeEnum.FSSSignalsDiscovered, true },
                { JournalTypeEnum.JetConeBoost, true },
                { JournalTypeEnum.JoinACrew, true },
                { JournalTypeEnum.QuitACrew, true },
                { JournalTypeEnum.LaunchSRV, true },
                { JournalTypeEnum.SRVDestroyed, true },
                { JournalTypeEnum.LaunchVessel, true },
                { JournalTypeEnum.LeaveBody, true},
                { JournalTypeEnum.Loadout, true },
                { JournalTypeEnum.Location, true },
                { JournalTypeEnum.Liftoff, true },
                { JournalTypeEnum.Market, false },
                { JournalTypeEnum.MarketBuy, true},
                { JournalTypeEnum.MarketSell, true},
                { JournalTypeEnum.MassModuleStore, true },
                { JournalTypeEnum.ModuleBuy, true },
                { JournalTypeEnum.ModuleRetrieve, true },
                { JournalTypeEnum.ModuleSell, true },
                { JournalTypeEnum.ModuleStore, true },
                { JournalTypeEnum.ModuleSwap, true },
                { JournalTypeEnum.NavRoute, false},
                { JournalTypeEnum.NavRouteClear, false},
                { JournalTypeEnum.Powerplay, true },
                { JournalTypeEnum.RedeemVoucher, true},
                { JournalTypeEnum.Scan, true},
                { JournalTypeEnum.ScanBaryCentre, true},
                { JournalTypeEnum.SAAScanComplete, true },
                { JournalTypeEnum.SAASignalsFound, true },
                { JournalTypeEnum.ScanOrganic, true },
                { JournalTypeEnum.SellExplorationData, true },
                { JournalTypeEnum.MultiSellExplorationData, true},
                { JournalTypeEnum.SellOrganicData, true},
                { JournalTypeEnum.ShipTargeted, false },
                { JournalTypeEnum.SupercruiseEntry, true},
                { JournalTypeEnum.SellShipOnRebuy, true},
                { JournalTypeEnum.Shutdown, false },
                { JournalTypeEnum.StartJump, false },
                { JournalTypeEnum.ShipyardSell, true},
                { JournalTypeEnum.Synthesis, true},
                { JournalTypeEnum.Touchdown, true},
                { JournalTypeEnum.Undocked, true},
            };
        public override Dictionary<JournalTypeEnum, bool> EventsToParse => _eventsToParse;
        public Dictionary<string, FactionData> Factions => factions;
        public StarSystem? CurrentSystem { get; private set; }
        public SystemBody? CurrentBody { get; private set; }
        /// <summary>Where the user has been since jumping in to the system, in order. The last is where they are, or the last place they were known to be.</summary>
        public IReadOnlyList<int> GetVisitedBodies(ulong address) => address == visitedSystem ? visitedBodies : [];
        private IReadOnlyList<int> visitedBodies = [];
        private ulong visitedSystem;
        public StationMarket? CurrentMarket { get; private set; }
        public List<WatchedMarket> WatchedMarkets { get; private set; } = [];
        public string? CurrentBody_Station { get; private set; }
        public ulong CurrentMarketID { get; private set; } = 0;
        public ShipInfo? CurrentShipInfo { get; private set; }
        public IEnumerable<ShipCargo>? CurrentShipCargo => CurrentShipInfo?.Cargo;
        public IReadOnlyDictionary<ODMVVM.Helpers.Commodity, IReadOnlyList<CommodityPurchase>> MarketPurchases => marketPurchases;
        public DateTime LastLoginTime { get; private set; }
        public Dictionary<ColonisationBuild, int> ColonisationWishList => colonisationWishList;
        public ConcurrentDictionary<ulong, StarSystem> Systems => systems;
        public List<StarSystem> CurrentRoute => currentRoute;
        public IEnumerable<ShipInfo> Ships => commandersShips.Values;
        public Station? CurrentStation => currentStation;
        /// <summary>Where we have been told to dock. Null once docked, or when the permission has gone.</summary>
        public AssignedPad? AssignedPad { get; private set; }
        public OrganicScanItem? CurrentBioItem { get; private set; }
        private RadarVehiclePin? _parkedShipPin;
        public RadarVehiclePin? ParkedShipPin
        {
            get => _parkedShipPin;
            private set
            {
                if (_parkedShipPin == value) return;
                _parkedShipPin = value;
                if (IsLive)
                    RadarVehiclePinUpdated.Invoke(this, value);
            }
        }

        /// <summary>There can be more than one out, each with its own ID. Replaced when changed, as views read it on another thread.</summary>
        private IReadOnlyDictionary<long, RadarVehiclePin> _parkedSrvPins = new Dictionary<long, RadarVehiclePin>();
        public IEnumerable<RadarVehiclePin> ParkedSrvPins => _parkedSrvPins.Values;
        /// <summary>What each SRV is, as only launching and docking say so.</summary>
        private readonly Dictionary<long, string> srvTypes = [];

        private RadarVehiclePin? _parkedNomadPin;
        public RadarVehiclePin? ParkedNomadPin
        {
            get => _parkedNomadPin;
            private set
            {
                if (_parkedNomadPin == value) return;
                _parkedNomadPin = value;
                if (IsLive)
                    RadarVehiclePinUpdated.Invoke(this, value);
            }
        }
        #endregion

        #region Events
        public ODEventHandler<StarSystem?> CurrentSystemChanged = new();
        public ODEventHandler<string?> CurrentBody_StationChanged = new();
        public ODEventHandler<StationMarket?> MarketEvent = new();
        public ODEventHandler<ShipInfo?> ShipChangedEvent = new();
        public ODEventHandler<ShipInfo?> ShipCargoUpdatedEvent = new();
        public ODEventHandler<ShipInfo?> ShipStatsUpdated = new();
        public ODEventHandler BountiesUpdated = new();
        public ODEventHandler<CommodityPurchase> PurchasesUpdated = new();
        public ODEventHandler<WatchedMarket> WatchedMarketUpdated = new();
        public ODEventHandler<WatchedMarketsUpdatedEventArgs> WatchedMarketsUpdated = new();
        public ODEventHandler<SystemUpdatedEventArgs> SystemUpdated = new();
        public ODEventHandler<StarSystem> SystemBodiesUpdated = new();
        public ODEventHandler<BodyUpdatedEventArgs> BodyUpdated = new();
        public ODEventHandler<BodyAddedEventArgs> BodyAdded = new();
        public ODEventHandler<Station?> Docked = new();
        public ODEventHandler<AssignedPad?> AssignedPadChanged = new();
        public ODEventHandler<List<StarSystem>> CurrentRouteChanged = new();
        public ODEventHandler<SystemDestination> DestinationUpdated = new();
        public ODEventHandler CartoDataSold = new();
        public ODEventHandler<OrganicScanItem> OnBioDataUpdated = new();
        public ODEventHandler OnBioDataSold = new();
        public ODEventHandler<StatusFileEvent> SurfaceStatusUpdated = new();
        /// <summary>The last one of that, for what is opened later. Null if there hasn't been one for this commander.</summary>
        public StatusFileEvent? LastSurfaceStatus => journalManager is JournalManager { LastStatus: { } last } && last.CommanderId == settings.SelectedCommanderID ? last : null;
        /// <summary>The ID of a body we flew away from. The game doesn't always say so before a jump.</summary>
        public ODEventHandler<long> BodyLeft = new();
        public ODEventHandler<RadarVehiclePin?> RadarVehiclePinUpdated = new();
        public ODEventHandler<StarSystem> FSDTarget = new();
        #endregion

        public override void ClearData()
        {
            odyssey = false;
            currentCommanderId = -1;
            crew.Reset();
            systems.Clear();
            bountiesManager.Reset();
            CurrentSystem = null;
            CurrentShipInfo = null;
            commanderPower = null;
            CurrentBody_Station = null;
            lastDockingRequest = null;
            SetAssignedPad(null);
            ClearVisitedBodies(0);
            ClearAllVehiclePins();
            latitude = 0;
            longitude = 0;
            CurrentSystemChanged?.Invoke(this, null);
            MarketEvent?.Invoke(this, null);
            ShipChangedEvent?.Invoke(this, null);
            ShipCargoUpdatedEvent?.Invoke(this, null);
            marketPurchases.Clear();
            LastLoginTime = DateTime.MinValue;
            marketController.ClearData();
            commandersShips.Clear();
            WatchedMarkets.Clear();
            ignoredCartoSystems.Clear();
            _visitTimestamps.Clear();
            IsLive = false;
            journalManager.StopStatusWatcher(this);
        }

        public override void Dispose()
        {
            journalManager.UnregisterLogProcessor(this);
        }

        public override DateTime GetJournalAge(DateTime defaultAge)
        {
            return defaultAge;
        }

        public override Task ParseHistoryStream(JournalEntry entry)
        {
            ParseJournalEvent(entry);
            return Task.CompletedTask;
        }

        public override void ParseJournalEvent(JournalEntry evt)
        {
            if (!EventsToParse.ContainsKey(evt.EventType))
                return;

            crew.Update(evt);

            switch (evt.EventData)
            {
                case FileheaderEvent.FileheaderEventArgs fileheader: HandleFileheader(fileheader); break;
                case LoadGameEvent.LoadGameEventArgs loadGame: HandleLoadGame(loadGame); break;
                case GameModeChangeEvent.GameModeChangeEventArgs gameModeChangeEvent: HandleGameModeChange(gameModeChangeEvent); break;
                case ApproachBodyEvent.ApproachBodyEventArgs approachBody: HandleApproachBody(approachBody); break;
                case BountyEvent.BountyEventArgs bounty: HandleBounty(bounty); break;
                case CargoEvent.CargoEventArgs: HandleCargo(); break;
                case CarrierJumpEvent.CarrierJumpEventArgs carrierJump: HandleCarrierJump(carrierJump); break;
                case CodexEntryEvent.CodexEntryEventArgs codexEntry: HandleCodexEntry(codexEntry); break;
                case CommanderEvent.CommanderEventArgs commander: HandleCommander(commander); break;
                case CommitCrimeEvent.CommitCrimeEventArgs commitCrimeEvent: HandleCommitCrime(commitCrimeEvent); break;
                case DiedEvent.DiedEventArgs died: HandleDied(died); break;
                case DisembarkEvent.DisembarkEventArgs disembark: HandleDisembark(disembark); break;
                case EmbarkEvent.EmbarkEventArgs embark: HandleEmbark(embark); break;
                case DockedEvent.DockedEventArgs docked: HandleDocked(docked); break;
                case DockingCancelledEvent.DockingCancelledEventArgs:
                case DockingTimeoutEvent.DockingTimeoutEventArgs:
                case StartJumpEvent.StartJumpEventArgs:
                case ShutdownEvent.ShutdownEventArgs: SetAssignedPad(null); break;
                case DockingRequestedEvent.DockingRequestedEventArgs dockingRequested: HandleDockingRequested(dockingRequested); break;
                case DockingGrantedEvent.DockingGrantedEventArgs dockingGranted: HandleDockingGranted(dockingGranted); break;
                case DockingDeniedEvent.DockingDeniedEventArgs dockingDenied: HandleDockingDenied(dockingDenied); break;
                case DockSRVEvent.DockSRVEventArgs dockSRV: HandleDockSRV(dockSRV); break;
                case EngineerCraftEvent.EngineerCraftEventArgs craft: HandleEngineerCraft(craft); break;
                case FSSAllBodiesFoundEvent.FSSAllBodiesFoundEventArgs fssAll: HandleFSSAllBodiesFound(fssAll); break;
                case FSSBodySignalsEvent.FSSBodySignalsEventArgs fssBodySignals: HandleFSSBodySignals(fssBodySignals, evt); break;
                case FSSDiscoveryScanEvent.FSSDiscoveryScanEventArgs fssScan: HandleFSSDiscoveryScan(fssScan); break;
                case FSDJumpEvent.FSDJumpEventArgs fsdJump: HandleFSDJump(fsdJump); break;
                case FSDTargetEvent.FSDTargetEventArgs fsdTarget: HandleFSDTarget(fsdTarget); break;
                case FSSSignalDiscoveredEvent.FSSSignalDiscoveredEventArgs fss: HandleFSSSignalDiscovered(fss); break;
                case FSSSignalsDiscoveredEvent.FSSSignalsDiscoveredEventArgs fssSignals: HandleFSSSignalsDiscovered(fssSignals); break;
                case JetConeBoostEvent.JetConeBoostEventArgs jetConeBoost: HandleJetConeBoost(jetConeBoost); break;
                case LaunchSRVEvent.LaunchSRVEventArgs launchSrv: HandleLaunchSRV(launchSrv); break;
                case SRVDestroyedEvent.SRVDestroyedEventArgs srvDestroyed: HandleSRVDestroyed(srvDestroyed); break;
                case LaunchVesselEvent.LaunchVesselEventArgs launchVessel: HandleLaunchVessel(launchVessel); break;
                case LeaveBodyEvent.LeaveBodyEventArgs leaveBody: HandleLeaveBody(leaveBody); break;
                case LoadoutEvent.LoadoutEventArgs loadout: HandleLoadout(loadout); break;
                case LocationEvent.LocationEventArgs location: HandleLocation(location); break;
                case LiftoffEvent.LiftoffEventArgs liftOff: HandleLiftoff(liftOff); break;
                case MarketEvent.MarketEventArgs marketArgs: HandleMarket(marketArgs); break;
                case MarketBuyEvent.MarketBuyEventArgs marketBuy: HandleMarketBuy(marketBuy); break;
                case MarketSellEvent.MarketSellEventArgs sell: HandleMarketSell(sell); break;
                case MassModuleStoreEvent.MassModuleStoreEventArgs stored: UpdateShipModules(stored.ShipID, ship => ship.ModuleRemoved(stored)); break;
                case ModuleBuyEvent.ModuleBuyEventArgs bought: UpdateShipModules(bought.ShipID, ship => ship.ModuleFitted(bought)); break;
                case ModuleRetrieveEvent.ModuleRetrieveEventArgs retrieved: UpdateShipModules(retrieved.ShipID, ship => ship.ModuleFitted(retrieved)); break;
                case ModuleSellEvent.ModuleSellEventArgs sold: UpdateShipModules(sold.ShipID, ship => ship.ModuleRemoved(sold)); break;
                case ModuleStoreEvent.ModuleStoreEventArgs stored: UpdateShipModules(stored.ShipID, ship => ship.ModuleRemoved(stored)); break;
                case ModuleSwapEvent.ModuleSwapEventArgs swap: UpdateShipModules(swap.ShipID, ship => ship.ModulesSwapped(swap)); break;
                case NavRouteEvent.NavRouteEventArgs: HandleNavRoute(); break;
                case NavRouteClearEvent.NavRoutClearEventArgs: HandleNavRouteClear(); break;
                case PowerplayEvent.PowerplayEventArgs powerPlay: HandlePowerplay(powerPlay); break;
                case RedeemVoucherEvent.RedeemVoucherEventArgs redeemVoucher: HandleRedeemVoucher(redeemVoucher); break;
                case SAAScanCompleteEvent.SAAScanCompleteEventArgs saaScan: HandleSAAScanComplete(saaScan, evt); break;
                case SAASignalsFoundEvent.SAASignalsFoundEventArgs saaSignals: HandleSAASignalsFound(saaSignals, evt); break;
                case ScanEvent.ScanEventArgs scan: HandleScan(scan, evt); break;
                case ScanBaryCentreEvent.ScanBaryCentreEventArgs baryCentre: HandleScanBaryCentre(baryCentre); break;
                case ScanOrganicEvent.ScanOrganicEventArgs scanOrganic: HandleScanOrganic(scanOrganic); break;
                case SellExplorationDataEvent.SellExplorationDataEventArgs sellData: HandleSellExplorationData(sellData); break;
                case MultiSellExplorationDataEvent.MultiSellExplorationDataEventArgs multiSell: HandleMultiSellExplorationData(multiSell); break;
                case SellOrganicDataEvent.SellOrganicDataEventArgs sellOrganic: HandleSellOrganicData(sellOrganic); break;
                case ShipTargetedEvent.ShipTargetedEventArgs shipTargeted: HandleShipTargeted(shipTargeted); break;
                case SellShipOnRebuyEvent.SellShipOnRebuyEventArgs sellOnRebuy: HandleSellShipOnRebuy(sellOnRebuy); break;
                case ShipyardSellEvent.ShipyardSellEventArgs shipyardSell: HandleShipyardSell(shipyardSell); break;
                case SupercruiseEntryEvent.SupercruiseEntryEventArgs supercruiseEntry: HandleSupercruiseEntry(supercruiseEntry); break;
                case SynthesisEvent.SynthesisEventArgs synthesisEventArgs: HandleSynthesis(synthesisEventArgs); break;
                case TouchdownEvent.TouchdownEventArgs touchdownEventArgs: HandleTouchdown(touchdownEventArgs); break;
                case UndockedEvent.UndockedEventArgs: HandleUndocked(); break;
            }
        }

        public override void RunBeforeParsingHistory(int currentCmdrId)
        {
            currentCommanderId = currentCmdrId;
            bountiesManager.Initialise(currentCmdrId);
            marketController.ClearData();
            WatchedMarkets.Clear();
            colonisationWishList.Clear();
            var wishListItem = databaseProvider.GetColonisationWishList(currentCmdrId);
            foreach (var wish in wishListItem)
            {
                colonisationWishList.TryAdd(wish.Key, wish.Value);
            }
        }

        public override void RunAfterParsingHistory()
        {
            journalManager.StartStatusWatcher(this);

            GetShipCargo();

            var market = marketController.GetMarket();

            if (market != null)
            {
                if (carrierNames.TryGetValue(market.StationName, out var name))
                {
                    market.StationName = name;
                }
                MarketEvent?.Invoke(this, CurrentMarket);
            }

            var watchedMarkets = databaseProvider.GetWatchedMarkets(settings.SelectedCommanderID);

            if (watchedMarkets != null)
            {
                WatchedMarkets = watchedMarkets;
            }

            if (databaseProvider is ODEliteTrackerDatabaseProvider provider)
            {
                var ignored = provider.GetIgnoredCartoSystemsDictionary(settings.SelectedCommanderID);

                ignoredCartoSystems.Clear();

                foreach (var kvp in ignored)
                {
                    ignoredCartoSystems.Add(kvp.Key, kvp.Value);
                }
            }
            base.RunAfterParsingHistory();
        }

        public override void SetStoreLiveStatus(bool v)
        {
            var bodiesWithBio = CurrentSystem?.Bodies.Where(x => x.Value.BioSignalCount > 0);

            if (bodiesWithBio != null && bodiesWithBio.Any())
            {
                foreach (var body in bodiesWithBio)
                {
                    body.Value.GetExoPredictions(DateTime.UtcNow, codexStore);
                }
            }
            base.SetStoreLiveStatus(v);

            if (v)
            {
                //NavRoute isn't replayed from the journal on startup, so read the saved route when the app goes live
                CheckRoute();
                if (ParkedShipPin != null) RadarVehiclePinUpdated.Invoke(this, ParkedShipPin);
                foreach (var pin in ParkedSrvPins) RadarVehiclePinUpdated.Invoke(this, pin);
                if (ParkedNomadPin != null) RadarVehiclePinUpdated.Invoke(this, ParkedNomadPin);
            }
        }

        public override void SaveData()
        {
            if (currentCommanderId <= 0)
                return;
            databaseProvider.SaveWatchedMarkets(WatchedMarkets, settings.SelectedCommanderID);
            databaseProvider.UpdateColonisationWishList(settings.SelectedCommanderID, colonisationWishList);
        }
    }
}
