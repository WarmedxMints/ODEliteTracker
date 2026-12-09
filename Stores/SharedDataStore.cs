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

namespace ODEliteTracker.Stores
{
    public sealed record RadarVehiclePin(double Latitude, double Longitude, string Label);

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
        private readonly BountiesManager bountiesManager;
        private readonly MaterialTraderService materialTraderService;
        private readonly Dictionary<ODMVVM.Helpers.Commodity, List<CommodityPurchase>> marketPurchases = [];
        private Station? currentStation;
        private readonly Dictionary<ColonisationBuild, int> colonisationWishList = [];
        private int currentCommanderId = -1;
        private readonly Dictionary<string, string> stationTypes = new(StringComparer.InvariantCultureIgnoreCase);
        private readonly Dictionary<string, string> carrierNames = new(StringComparer.InvariantCultureIgnoreCase);
        private readonly Dictionary<ulong, string> carrierNamesByMarketID = [];
        private readonly Dictionary<int, ShipInfo> commandersShips = [];
        private List<StarSystem> currentRoute = [];
        private bool inMainGame = true;
        private bool onFoot;
        private readonly Dictionary<ulong, string> ignoredCartoSystems = [];
        #endregion

        #region Public Properties
        public override string StoreName => "Shared Data";
        public override Dictionary<JournalTypeEnum, bool> EventsToParse
        {
            get => new()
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
                { JournalTypeEnum.DockingDenied, false },
                { JournalTypeEnum.DockSRV, true },
                { JournalTypeEnum.Disembark, true },
                { JournalTypeEnum.Embark, true },
                { JournalTypeEnum.FSDJump, true},
                { JournalTypeEnum.FSDTarget, false },
                { JournalTypeEnum.FSSAllBodiesFound, true },
                { JournalTypeEnum.FSSBodySignals, true },
                { JournalTypeEnum.FSSDiscoveryScan, true },
                { JournalTypeEnum.FSSSignalDiscovered, true },
                { JournalTypeEnum.FSSSignalsDiscovered, true },
                { JournalTypeEnum.JetConeBoost, true },
                { JournalTypeEnum.LaunchSRV, true },
                { JournalTypeEnum.LaunchVessel, true },
                { JournalTypeEnum.LeaveBody, true},
                { JournalTypeEnum.Loadout, true },
                { JournalTypeEnum.Location, true },
                { JournalTypeEnum.Liftoff, true },
                { JournalTypeEnum.Market, false },
                { JournalTypeEnum.MarketBuy, true},
                { JournalTypeEnum.MarketSell, true},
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
                { JournalTypeEnum.ShipyardSell, true},
                { JournalTypeEnum.Synthesis, true},
                { JournalTypeEnum.Touchdown, true},
                { JournalTypeEnum.Undocked, true},
            };
        }
        public Dictionary<string, FactionData> Factions => factions;
        public StarSystem? CurrentSystem { get; private set; }
        public SystemBody? CurrentBody { get; private set; }
        public StationMarket? CurrentMarket { get; private set; }
        public List<WatchedMarket> WatchedMarkets { get; private set; } = [];
        public string? CurrentBody_Station { get; private set; }
        public ulong CurrentMarketID { get; private set; } = 0;
        public ShipInfo? CurrentShipInfo { get; private set; }
        public IEnumerable<ShipCargo>? CurrentShipCargo => CurrentShipInfo?.Cargo;
        public Dictionary<ODMVVM.Helpers.Commodity, List<CommodityPurchase>> MarketPurchases => marketPurchases;
        public DateTime LastLoginTime { get; private set; }
        public Dictionary<ColonisationBuild, int> ColonisationWishList => colonisationWishList;
        public ConcurrentDictionary<ulong, StarSystem> Systems => systems;
        public List<StarSystem> CurrentRoute => currentRoute;
        public IEnumerable<ShipInfo> Ships => commandersShips.Values;
        public Station? CurrentStation => currentStation;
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

        private RadarVehiclePin? _parkedSrvPin;
        public RadarVehiclePin? ParkedSrvPin
        {
            get => _parkedSrvPin;
            private set
            {
                if (_parkedSrvPin == value) return;
                _parkedSrvPin = value;
                if (IsLive)
                    RadarVehiclePinUpdated.Invoke(this, value);
            }
        }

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
        public ODEventHandler<List<StarSystem>> CurrentRouteChanged = new();
        public ODEventHandler<SystemDestination> DestinationUpdated = new();
        public ODEventHandler CartoDataSold = new();
        public ODEventHandler<OrganicScanItem> OnBioDataUpdated = new();
        public ODEventHandler OnBioDataSold = new(); 
        public ODEventHandler<StatusFileEvent> SurfaceStatusUpdated = new();
        public ODEventHandler<RadarVehiclePin?> RadarVehiclePinUpdated = new();
        #endregion

        public override void ClearData()
        {
            odyssey = false;
            currentCommanderId = -1;
            systems.Clear();
            bountiesManager.Reset();
            CurrentSystem = null;
            CurrentShipInfo = null;
            commanderPower = null;
            CurrentBody_Station = null;
            ClearAllVehiclePins();
            latitude = 0;
            longitude = 0;
            CurrentSystemChanged?.Invoke(this, null);
            MarketEvent?.Invoke(this, null);
            ShipChangedEvent?.Invoke(this, null);
            ShipCargoUpdatedEvent?.Invoke(this, null);
            MarketPurchases.Clear();
            LastLoginTime = DateTime.MinValue;
            marketController.ClearData();
            commandersShips.Clear();
            WatchedMarkets.Clear();
            ignoredCartoSystems.Clear();
            IsLive = false;
            journalManager.StopStatusWatcher(this);
        }
        private void ClearAllVehiclePins()
        {
            ParkedShipPin = null;
            ParkedSrvPin = null;
            ParkedNomadPin = null;
            _nomadId = 0;
        }
        private static bool HasValidCoords(double lat, double lon) =>
             Math.Abs(lat) > 0.001 || Math.Abs(lon) > 0.001;

        private bool IsNomadEvent(long? eventId) =>
            _nomadId > 0 && eventId.HasValue && eventId.Value == _nomadId;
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

            switch (evt.EventData)
            {
                case FileheaderEvent.FileheaderEventArgs fileheader:
                    odyssey = fileheader.Odyssey;
                    break;
                case LoadGameEvent.LoadGameEventArgs loadGame:
                    CurrentBody = null;
                    LastLoginTime = loadGame.Timestamp;
                    UpdateCurrentSystem(null);
                    UpdateCurrentBody_Station(string.Empty);
                    CurrentMarketID = 0;
                    break;
                case GameModeChangeEvent.GameModeChangeEventArgs gameModeChangeEvent:
                    inMainGame = gameModeChangeEvent.GameMode == "MainGame";
                    break;
                case ApproachBodyEvent.ApproachBodyEventArgs approachBody:
                    CurrentBody = CurrentSystem?.Bodies.FirstOrDefault(x => x.Key == approachBody.BodyID).Value;

                    if (CurrentBody != null)
                        CurrentBody.Landable = true;
                    UpdateCurrentBody_Station(approachBody.Body);
                    
                    //Update exploration view target body
                    if (IsLive)
                        DestinationUpdated.Invoke(this, new SystemDestination(approachBody.StarSystem, approachBody.BodyID, approachBody.Body));
                    break;
                case BountyEvent.BountyEventArgs bounty:
                    if (bounty.Rewards is null || bounty.Rewards.Count == 0)
                        break;

                    foreach (var reward in bounty.Rewards)
                    {
                        bountiesManager.AddBounty(new VoucherClaim(VoucherType.Bounty, reward.Faction, reward.Reward, bounty.Timestamp));
                    }

                    FireBountiesChangedIfLive();
                    break;

                case CargoEvent.CargoEventArgs:
                    GetShipCargo();
                    break;
                case CarrierJumpEvent.CarrierJumpEventArgs carrierJump:
                    if (carrierJump.SystemAddress != CurrentSystem?.Address)
                        stationTypes.Clear();
                    carrierJump.StationName = CheckForCarrierNames(carrierJump.StationType, carrierJump.StationName, carrierJump.MarketID);
                    UpdateCurrentSystem(new(carrierJump));
                    string? bodyStn = null;
                    if (string.IsNullOrEmpty(carrierJump.Body) == false)
                    {
                        bodyStn = carrierJump.Body;
                    }
                    if (string.IsNullOrEmpty(carrierJump.StationName) == false)
                    {
                        bodyStn = carrierJump.StationName;
                    }
                    UpdateCurrentBody_Station(bodyStn);
                    AddFactions(carrierJump.Factions);

                    if (carrierJump.Population == 0 || carrierJump.SystemFaction is null || carrierJump.Factions is null || carrierJump.Factions.Count == 0)
                    {
                        SystemNotification(carrierJump.StarSystem,
                        [
                            "Unpopulated",
                            carrierJump.SystemSecurity_Localised,
                        ]);
                        break;
                    }

                    SystemNotification(carrierJump.StarSystem,
                        [
                            carrierJump.SystemFaction.Name,
                            $"Population : {EliteHelpers.FormatNumber(carrierJump.Population ?? 0)}",
                            carrierJump.SystemAllegiance,
                            carrierJump.SystemFaction.FactionState,
                            carrierJump.SystemSecurity_Localised,
                            EliteHelpers.FactionReputationToString(carrierJump.Factions.FirstOrDefault(x => string.Equals(x.Name, carrierJump.SystemFaction.Name))?.MyReputation)
                        ]);
                    break;
                case CodexEntryEvent.CodexEntryEventArgs codexEntry:
                    if (string.Equals("$Codex_SubCategory_Organic_Structures;", codexEntry.SubCategory, StringComparison.OrdinalIgnoreCase) == false)
                        break;

                    if (!systems.TryGetValue(codexEntry.SystemAddress, out var codexSystem))
                        break;
                    if (!codexSystem.Bodies.TryGetValue(codexEntry.BodyID, out var codexBody))
                        break;

                    if (codexBody.OrganicScanItems is not null)
                    {
                        var genusArray = codexEntry.Name.Split('_').Take(3);
                        var genus = string.Join('_', genusArray);
                        var knownBios = codexBody.OrganicScanItems.Where(x => x.GenusCodex.StartsWith(genus));

                        if (knownBios != null && knownBios.Count() > 1)
                        {
                            var speciesArray = codexEntry.Name.Split('_').Take(4);
                            var species = string.Join('_', speciesArray);
                            foreach (var bio in knownBios)
                            {
                                if (bio.SpeciesCodex.StartsWith(species, StringComparison.InvariantCultureIgnoreCase))
                                {
                                    if (bio.UpdateFromCodex(codexEntry))
                                        TriggerBioUpdatedIfLive(bio, true);
                                    continue;
                                }
                                bio.ScanStage = OrganicScanStage.Prediction;
                                OnBioDataUpdated?.Invoke(this, bio);
                            }
                            codexBody.UpdateBioMinMaxValue();
                            break;
                        }

                        if (knownBios != null && knownBios.Count() == 1)
                        {
                            var bio = knownBios.First();
                            if (bio.GenusCodex.StartsWith(genus, StringComparison.InvariantCultureIgnoreCase))
                            {
                                if (bio.UpdateFromCodex(codexEntry))
                                    TriggerBioUpdatedIfLive(bio, true);
                                break;
                            }
                        }

                        //Fall back when it wasn't predicted but was found by the DSS
                        var knownBio = codexBody.OrganicScanItems.FirstOrDefault(x => codexEntry.Name_Localised.StartsWith(x.GenusLocalised, StringComparison.InvariantCultureIgnoreCase));

                        if (knownBio is not null)
                        {
                            if(knownBio.UpdateFromCodex(codexEntry))
                                TriggerBioUpdatedIfLive(knownBio, true);
                            break;
                        }

                        knownBio = codexBody.OrganicScanItems.FirstOrDefault(x => x.GenusLocalised == "Not Predicted");
                        if (knownBio is not null)
                        {
                            if (knownBio.UpdateFromCodex(codexEntry))
                                TriggerBioUpdatedIfLive(knownBio, true);
                            break;
                        }

                        knownBio = new(codexEntry, codexBody);
                        TriggerBioUpdatedIfLive(knownBio, true);
                        break;
                    }

                    var newCodexBio = new OrganicScanItem(codexEntry, codexBody);
                    codexBody.OrganicScanItems = [newCodexBio];
                    TriggerBioUpdatedIfLive(newCodexBio, true);
                    break;
                case CommanderEvent.CommanderEventArgs commander:
                    LastLoginTime = commander.Timestamp;
                    break;
                case CommitCrimeEvent.CommitCrimeEventArgs commitCrimeEvent:
                    if (!IsLive)
                        break;
                    notificationService.ShowCrimeNotification(commitCrimeEvent);
                    break;
                case DiedEvent.DiedEventArgs died:
                    if (!inMainGame)
                        break;
                    CurrentBioItem = null;
                    bountiesManager.Reset();

                    if (onFoot == false)
                    {
                        var unsold = systems.Where(x => x.Value.UnsoldCount > 0);

                        foreach (var unsoldSystem in unsold)
                        {
                            unsoldSystem.Value.MarkBodiesLost();
                        }
                    }

                    var unSoldExo = systems.Values.Where(x => x.HasSoldExo);

                    foreach (var unSold in unSoldExo)
                    {
                        unSold.MarkExoLost();
                    }
                    break;
                case DisembarkEvent.DisembarkEventArgs disembark:
                    if (!inMainGame)
                        break;
                    onFoot = disembark.OnPlanet;
                    if (disembark.SRV)
                    {
                        if (HasValidCoords(latitude, longitude))
                        {
                            if (IsNomadEvent(disembark.ID))
                                ParkedNomadPin = new RadarVehiclePin(latitude, longitude, "NOMAD");
                            else
                                ParkedSrvPin = new RadarVehiclePin(latitude, longitude, "SRV");
                        }
                        break;
                    }
                    if (HasValidCoords(latitude, longitude))
                        ParkedShipPin = new RadarVehiclePin(latitude, longitude, "SHIP");
                    break;
                case EmbarkEvent.EmbarkEventArgs embark:
                    if (!inMainGame)
                        break;
                    if (embark.SRV)
                    {
                        if (IsNomadEvent(embark.ID))
                            ParkedNomadPin = null;
                        else
                            ParkedSrvPin = null;
                    }
                    else
                    {
                        ParkedShipPin = null;
                    }
                    if (embark.SRV || embark.Taxi || embark.Multicrew)
                        break;
                    onFoot = false;
                    break;
                case DockedEvent.DockedEventArgs docked:
                    CurrentMarketID = docked.MarketID;
                    var originalName = docked.StationName;
                    var stationName = docked.StationName_Localised ?? docked.StationName;
                    stationName = stationName.Replace("$EXT_PANEL_ColonisationShip;", "Colonisation Ship -");

                    if (docked.StationType == "FleetCarrier" && carrierNames.TryGetValue(stationName, out var name))
                    {
                        stationName = name;
                    }

                    UpdateCurrentBody_Station(stationName);

                    if (CurrentSystem != null)
                    {
                        currentStation = new(docked, new(CurrentSystem), CurrentSystem, stationName);
                    }

                    if (IsLive == false)
                        break;

                    Docked?.Invoke(this, currentStation);

                    Task.Run(async () =>
                    {
                        var market = await marketController.GetMarket(docked);
                  
                        UpdateMarkets(market);
                    });

                    var stationFaction = docked.StationFaction.Name;

                    if (stationFaction.Equals("FleetCarrier", StringComparison.OrdinalIgnoreCase))
                    {
                        stationFaction = docked.StationServices.Contains("squadronBank") ? "Squadron Carrier" : "Personal Carrier";
                    }

                    var stationType = EliteJournalReaderHelpers.StationTypeText(docked.StationType);

                    if (string.Equals(docked.StationState, "Construction") && stationTypes.TryGetValue(originalName, out var type))
                    {
#if DEBUG 
                        Trace.WriteLine($"Converted Station Type from {stationType} to {type}");
#endif
                        stationType = type;
                    }
                    var args = new NotificationArgs(stationName,
                        [
                            $"{stationType}",
                            $"{stationFaction}",
                            $"{docked.StationGovernment_Localised ?? docked.StationGovernment}",
                            $"{docked.StationEconomy_Localised ?? docked.StationEconomy}",
                            $"{docked.LandingPads.LandPadText()}"
                        ],
                        NotificationOptions.Station);

                    notificationService.ShowBasicNotification(args);
                    break;
                case DockingDeniedEvent.DockingDeniedEventArgs dockingDenied:
                    notificationService.ShowDockingNotification("Docking Denied", dockingDenied.Reason);
                    break;
                case DockSRVEvent.DockSRVEventArgs dockSRV:
                    onFoot = false;
                    bool isNomadDock = IsNomadEvent(dockSRV.ID)
                            || string.Equals(dockSRV.SRVType, "lander01", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(dockSRV.SRVType_Localised, "Nomad", StringComparison.OrdinalIgnoreCase);

                    if (isNomadDock)
                    {
                        ParkedNomadPin = null;
                        _nomadId = 0;
                        break;
                    }
                    ParkedSrvPin = null;
                    break;                
                case FSSAllBodiesFoundEvent.FSSAllBodiesFoundEventArgs fssAll:
                    if (systems.TryGetValue(fssAll.SystemAddress, out var fssAllSystem))
                    {
                        fssAllSystem.DiscoveredBodyCount = fssAll.Count;
                        fssAllSystem.AllBodiesFound = true;
                        if (IsLive)
                            SystemUpdated?.Invoke(this, new(JournalTypeEnum.FSSAllBodiesFound, fssAllSystem));
                    }
                    break;
                case FSSBodySignalsEvent.FSSBodySignalsEventArgs fssBodySignals:
                    if (systems.TryGetValue(fssBodySignals.SystemAddress, out var fssBodySignalsSystem))
                    {
                        var (body, added, updated, shouldNotify, shouldCheckPredictions) = fssBodySignalsSystem.AddBody(fssBodySignals);

                        //Nothing to do as waiting for scan for details
                        if (!IsLive || added)
                            break;

                        if (shouldCheckPredictions)
                        {
                            var (hasPredictions, newCodexEntries, newSpeciesEntries) = body.GetExoPredictions(fssBodySignals.Timestamp, codexStore);

                            if (!hasPredictions)
                                break;

                            notificationService.NewExoNotifications(body, newCodexEntries, newSpeciesEntries);
                        }
                        FireBodyUpdated(evt.EventType, body);
                    }
                    break;
                case FSSDiscoveryScanEvent.FSSDiscoveryScanEventArgs fssScan:
                    if (systems.TryGetValue(fssScan.SystemAddress, out var fssScanSystem))
                    {
                        fssScanSystem.DiscoveredBodyCount = fssScan.BodyCount;
                        fssScanSystem.AllBodiesFound = fssScan.Progress >= 1;
                        if (IsLive)
                            SystemUpdated?.Invoke(this, new(JournalTypeEnum.FSSDiscoveryScan, fssScanSystem));
                    }
                    break;
                case FSDJumpEvent.FSDJumpEventArgs fsdJump:
                    if (fsdJump.SystemAddress != CurrentSystem?.Address)
                        stationTypes.Clear();
                    onFoot = false;
                    CurrentBioItem = null;
                    ClearAllVehiclePins();
                    if (CurrentShipInfo != null)
                    {
                        CurrentShipInfo.CurrentBoostValue = 1;
                        if (IsLive)
                            ShipStatsUpdated?.Invoke(this, CurrentShipInfo);
                    }
                    CurrentBody = null;
                    UpdateCurrentSystem(new(fsdJump));
                    string systemVisits = CurrentSystem?.SystemVisits.ToString("N0") ?? "?";
                    UpdateCurrentBody_Station(null);
                    AddFactions(fsdJump.Factions);
                    if (fsdJump.SystemFaction is null || fsdJump.Factions is null || fsdJump.Factions.Count == 0)
                    {
                        SystemNotification(fsdJump.StarSystem,
                        [
                            "Unpopulated",
                            fsdJump.SystemSecurity_Localised,
                            $"Visit # {systemVisits}"
                        ]);
                        break;
                    }
                    SystemNotification(fsdJump.StarSystem,
                    [
                            fsdJump.SystemFaction.Name,
                            $"Population : {EliteHelpers.FormatNumber(fsdJump.Population)}",
                            fsdJump.SystemAllegiance,
                            //fsdJump.SystemFaction.FactionState,
                            fsdJump.ControllingFactionState,
                            fsdJump.SystemSecurity_Localised,
                            EliteHelpers.FactionReputationToString(fsdJump.Factions.FirstOrDefault(x => string.Equals(x.Name, fsdJump.SystemFaction.Name))?.MyReputation),
                            $"Visit # {systemVisits}"
                        ]);
                    break;
                case FSDTargetEvent.FSDTargetEventArgs fsdTarget:
                    systems.TryGetValue(fsdTarget.SystemAddress, out var system);

                    system ??= new StarSystem(fsdTarget);

                    if (currentRoute.Contains(system))
                    {
                        //Nothing to do as the system is in route
                        break;
                    }
                    systems.TryAdd(fsdTarget.SystemAddress, system);
                    currentRoute = [system];

                    if (IsLive)
                        CurrentRouteChanged?.Invoke(this, currentRoute);
                    break;
                case FSSSignalDiscoveredEvent.FSSSignalDiscoveredEventArgs fss:
                    ProcessFSSSignal(fss);
                    break;
                case FSSSignalsDiscoveredEvent.FSSSignalsDiscoveredEventArgs fssSignals:
                    foreach (var signal in fssSignals.Signals)
                    {
                        ProcessFSSSignal(signal);
                    }
                    break;
                case JetConeBoostEvent.JetConeBoostEventArgs jetConeBoost:
                    CurrentShipInfo?.UpdateCurrentBoost(jetConeBoost);
                    if (IsLive)
                    {
                        ShipStatsUpdated?.Invoke(this, CurrentShipInfo);
                    }
                    break;
                case LaunchSRVEvent.LaunchSRVEventArgs launchSrv:
                    onFoot = true;
                    if (ParkedShipPin == null && HasValidCoords(latitude, longitude))
                    {
                        ParkedShipPin = new RadarVehiclePin(latitude, longitude, "SHIP");
                    }
                    break;
                case LaunchVesselEvent.LaunchVesselEventArgs launchVessel:
                    onFoot = true;
                    if (string.Equals(launchVessel.VesselType, "lander01", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(launchVessel.VesselType_Localised, "Nomad", StringComparison.OrdinalIgnoreCase))
                    {
                        _nomadId = launchVessel.ID;
                    }
                    // Mothership hovers/dismisses on vessel launch
                    ParkedShipPin = null;
                    break;
                case LeaveBodyEvent.LeaveBodyEventArgs leaveBody:
                    CurrentBody = null;
                    CurrentBioItem = null;
                    UpdateCurrentBody_Station(null);
                    break;
                case LoadoutEvent.LoadoutEventArgs loadout:
                    UpdateShips(loadout);
                    if (IsLive)
                        ShipChangedEvent?.Invoke(this, CurrentShipInfo);
                    break;
                case LocationEvent.LocationEventArgs location:
                    if (location.SystemAddress != CurrentSystem?.Address)
                        stationTypes.Clear();

                    bool hasCoords = location.Latitude.HasValue && location.Longitude.HasValue
                        && HasValidCoords(location.Latitude.Value, location.Longitude.Value);

                    bool onSurface = hasCoords
                        || (location.OnFoot && location.BodyType == BodyType.Planet);

                    if (!onSurface)
                    {
                        ClearAllVehiclePins();
                    }
                    else if (hasCoords)
                    {
                        latitude = location.Latitude!.Value;
                        longitude = location.Longitude!.Value;

                        if (!location.InSRV && !location.OnFoot)
                        {
                            // Relogged inside a landed ship on a planet surface
                            ParkedShipPin = new RadarVehiclePin(latitude, longitude, "SHIP");
                        }
                        else if (location.InSRV)
                        {
                            // Relogged inside the Nomad or an SRV; clear its parked pin since you're driving it now
                            if (_nomadId > 0)
                                ParkedNomadPin = null;
                            else
                                ParkedSrvPin = null;
                        }
                    }
                    location.StationName = CheckForCarrierNames(location.StationType, location.StationName, location.MarketID);
                    UpdateCurrentSystem(new(location));
                    string? bodyStation = null;
                    if (string.IsNullOrEmpty(location.Body) == false)
                    {
                        bodyStation = location.Body;
                        CurrentBody = systems.FirstOrDefault(x => x.Key == location.SystemAddress).Value.Bodies.FirstOrDefault(x => x.Key == location.BodyID).Value;
                    }
                    if (string.IsNullOrEmpty(location.StationName) == false)
                    {
                        bodyStation = CheckForCarrierNames(location.StationType, location.StationName, location.MarketID);
                    }
                    UpdateCurrentBody_Station(bodyStation);
                    AddFactions(location.Factions);

                    if (location.BodyType == BodyType.Planet && CurrentSystem != null)
                    {
                        var body = new SystemBody(location, CurrentSystem);

                        CurrentSystem.AddBody(body);
                    }

                    if (location.SystemFaction is null || location.Factions is null || location.Factions.Count == 0)
                    {
                        SystemNotification(location.StarSystem,
                        [
                            "Unpopulated",
                            location.SystemSecurity_Localised,
                        ]);
                        break;
                    }

                    SystemNotification(location.StarSystem,
                        [
                            location.SystemFaction.Name,
                            $"Population : {EliteHelpers.FormatNumber(location.Population ?? 0)}",
                            location.SystemAllegiance,
                            location.ControllingFactionState,
                            location.SystemSecurity_Localised,
                            EliteHelpers.FactionReputationToString(location.Factions.FirstOrDefault(x => string.Equals(x.Name, location.SystemFaction.Name))?.MyReputation)
                        ]);
                    break;
                case LiftoffEvent.LiftoffEventArgs liftOff:
                    if (!liftOff.PlayerControlled)
                        break;

                    // If a Nomad is currently active, Liftoff corresponds to taking off in the Nomad
                    if (_nomadId > 0)
                    {
                        ParkedNomadPin = null;
                        break;
                    }

                    ParkedShipPin = null;
                    break;
                case MarketEvent.MarketEventArgs marketArgs:
                    Task.Factory.StartNew(async () =>
                    {
                        marketArgs.StationName = CheckForCarrierNames(marketArgs.StationType, marketArgs.StationName, marketArgs.MarketID);
                        var market = await marketController.GetMarket(marketArgs);
                        UpdateMarkets(market);
                    });
                    break;
                case MarketBuyEvent.MarketBuyEventArgs marketBuy:
                    if (currentStation == null
                        || CurrentSystem == null)
                    {
                        break;
                    }
                    var commodity = EliteCommodityHelpers.GetCommodityFromPartial(marketBuy.Type, marketBuy.Type_Localised);

                    var purcashedItem = marketController.GetMarketItemToBuy(commodity.FdevName, marketBuy.Type, commodity.Id);

                    if (purcashedItem != null)
                    {
                        purcashedItem.Stock -= marketBuy.Count;

                        if (purcashedItem.Stock < 0)
                            purcashedItem.Stock = 0;

                        MarketEvent?.Invoke(this, CurrentMarket);
                    }

                    //We don't care about fleet carrier purchases for the history
                    if (currentStation.StationType.Equals("FleetCarrier", StringComparison.OrdinalIgnoreCase))
                    {
                        break;
                    }

                    var purchase = new CommodityPurchase(commodity, currentStation, marketBuy.BuyPrice, marketBuy.Timestamp);

                    if (marketPurchases.TryGetValue(commodity, out var list))
                    {
                        var knownCommodity = list.FirstOrDefault(x => x.Commodity == commodity && x.Station.MarketID == currentStation.MarketID);

                        if (knownCommodity != null)
                        {
                            //Remove the older entry
                            list.Remove(knownCommodity);
                        }
                        list.Add(purchase);
                        if (IsLive)
                            PurchasesUpdated?.Invoke(this, purchase);
                        break;
                    }

                    marketPurchases.TryAdd(commodity, [purchase]);
                    if (IsLive)
                        PurchasesUpdated?.Invoke(this, purchase);
                    break;
                case MarketSellEvent.MarketSellEventArgs sell:
                    if (IsLive == false)
                        break;

                    var commod = EliteCommodityHelpers.GetCommodityFromPartial(sell.Type, string.IsNullOrEmpty(sell.Type_Localised) ? sell.Type : sell.Type_Localised);

                    var marketItem = marketController.GetMarketItemForSale(commod.FdevName, sell.Type, commod.Id);

                    if (marketItem != null)
                    {
                        marketItem.Demand -= sell.Count;

                        if (marketItem.Demand < 0)
                            marketItem.Demand = 0;

                        MarketEvent?.Invoke(this, CurrentMarket);
                    }

                    var known = WatchedMarkets.FirstOrDefault(x => x.MarketID == sell.MarketID);

                    if (known == null)
                        break;

                    var item = known.ItemsForPurchase.FirstOrDefault(x => string.Equals(x.Name, commod.FdevName));

                    if (item == null)
                    {
                        break;
                    }
                    item.Stock += sell.Count;
                    item.Demand -= sell.Count;

                    if (item.Demand <= 0)
                    {
                        known.ItemsForPurchase.Remove(item);
                    }

                    if (IsLive)
                    {
                        WatchedMarketUpdated?.Invoke(this, known);
                    }
                    break;
                case NavRouteEvent.NavRouteEventArgs:
                    var route = journalManager.ReadNavRouteJson(currentCommanderId);

                    if (route == null || route.Route.Any() == false)
                    {
                        SetNavRoute(null);
                        return;
                    }
                    SetNavRoute(route);
                    break;
                case NavRouteClearEvent.NavRoutClearEventArgs:
                    SetNavRoute(null);
                    break;
                case PowerplayEvent.PowerplayEventArgs powerPlay:
                    commanderPower = powerPlay.Power;
                    break;
                case RedeemVoucherEvent.RedeemVoucherEventArgs redeemVoucher:

                    if (!string.Equals(redeemVoucher.Type, "Bounty", StringComparison.OrdinalIgnoreCase))
                        break;

                    var bountiesRemoved = false;

                    if (redeemVoucher.Factions == null || redeemVoucher.Factions.Count == 0)
                    {
                        if (string.IsNullOrEmpty(redeemVoucher.Faction))
                            break;


                        bountiesRemoved = bountiesManager.FactionBountiesClaimed(redeemVoucher.Faction, redeemVoucher.Amount, redeemVoucher.BrokerPercentage);
                        if (bountiesRemoved)
                            FireBountiesChangedIfLive();
                        break;
                    }

                    foreach (var faction in redeemVoucher.Factions)
                    {
                        bountiesRemoved = bountiesManager.FactionBountiesClaimed(faction, redeemVoucher.BrokerPercentage) || bountiesRemoved;
                    }

                    if (bountiesRemoved)
                        FireBountiesChangedIfLive();
                    break;
                case SAAScanCompleteEvent.SAAScanCompleteEventArgs saaScan:
                    if (systems.TryGetValue(saaScan.SystemAddress, out var saaSystem))
                    {
                        var (body, updated, added) = saaSystem.AddBody(saaScan);

                        if (!IsLive)
                            break;

                        if (updated)
                        {
                            FireBodyUpdated(evt.EventType, body);
                        }
                    }
                    break;
                case SAASignalsFoundEvent.SAASignalsFoundEventArgs saaSignals:
                    //If it's a ring, we don't care
                    if (!saaSignals.HasBodySignals())
                        break;
                    if (systems.TryGetValue(saaSignals.SystemAddress, out var signalsSystem))
                    {
                        var (body, updated, added, checkPredictions) = signalsSystem.AddBody(saaSignals);

                        if (!IsLive)
                            break;

                        if (checkPredictions)
                            body.GetExoPredictions(saaSignals.Timestamp, codexStore);
                        body.UpdateBioMinMaxValue();
                        if (updated)
                        {
                            FireBodyUpdated(evt.EventType, body);
                        }
                    }
                    break;
                case ScanEvent.ScanEventArgs scan:
                    if (systems.TryGetValue(scan.SystemAddress, out var scanSystem))
                    {
                        var (body, updated, added, notify) = scanSystem.AddBody(scan, odyssey);
                        if (IsLive)
                        {
                            if (body.BioSignalCount > 0)
                            {
                                
                                var (hasPredictions, newCodexEntries, newSpeciesEntries) = body.GetExoPredictions(scan.Timestamp, codexStore);

                                if (hasPredictions)
                                    notificationService.NewExoNotifications(body, newCodexEntries, newSpeciesEntries);
                            }
                            if (added)
                                BodyAdded.Invoke(this, new(scanSystem, body));
                            if (updated)
                                BodyUpdated.Invoke(this, new(evt.EventType, body));

                            if (notify)
                            {
                                Application.Current.Dispatcher.InvokeAsync(async () =>
                                {
                                    notificationService.CheckForNotableNotifications(body);
                                });
                            }
                        }
                    }
                    break;
                case ScanBaryCentreEvent.ScanBaryCentreEventArgs baryCentre:
                    if (systems.TryGetValue(baryCentre.SystemAddress, out var baryCentreSystem))
                    {
                        (bool added, SystemBody body) = baryCentreSystem.AddBody(baryCentre);
                        if (added && IsLive)
                        {
                            BodyAdded?.Invoke(this, new(baryCentreSystem, body));
                        }
                    }
                    break;
                case ScanOrganicEvent.ScanOrganicEventArgs scanOrganic:
                    if (!systems.TryGetValue(scanOrganic.SystemAddress, out var organicSystem))
                        break;

                    if (!organicSystem.Bodies.TryGetValue(scanOrganic.Body, out var organicBody))
                        break;

                    if (organicBody.OrganicScanItems != null)
                    {
                        IEnumerable<OrganicScanItem>? knownBio = null;

                        if (scanOrganic.ScanType == OrganicScanStage.Log)
                        {
                            knownBio = organicBody.OrganicScanItems.Where(x => string.Equals(x.GenusCodex, scanOrganic.Genus, StringComparison.OrdinalIgnoreCase));
                        }
                        if (knownBio is null || !knownBio.Any())
                        {
                            knownBio = organicBody.OrganicScanItems.Where(x => x.Variants.Exists(v => string.Equals(v.VariantCodex, scanOrganic.Variant, StringComparison.OrdinalIgnoreCase)));
                        }

                        if (knownBio is not null && knownBio.Count() > 1)
                        {
                            bool found = false;
                            foreach (var bio in knownBio)
                            {
                                if (string.Equals(bio.SpeciesCodex, scanOrganic.Species, StringComparison.OrdinalIgnoreCase))
                                {
                                    if (bio.UpdateFromScan(scanOrganic, scanOrganic.Longitude, scanOrganic.Latitude))
                                        TriggerBioUpdatedIfLive(bio);
                                    found = true;
                                    continue;
                                }
                                bio.ScanStage = OrganicScanStage.Prediction;
                                OnBioDataUpdated?.Invoke(this, bio);
                            }
                            //Must be something not predicted
                            if (found == false)
                            {
                                var newBody_Bio = new OrganicScanItem(scanOrganic, organicBody, scanOrganic.Longitude, scanOrganic.Latitude);
                                TriggerBioUpdatedIfLive(newBody_Bio);
                            }
                            break;

                        }
                        if (knownBio is not null && knownBio.Count() == 1)
                        {
                            var bio = knownBio.First();
                            if (bio.UpdateFromScan(scanOrganic, scanOrganic.Longitude, scanOrganic.Latitude))
                                TriggerBioUpdatedIfLive(bio);
                            break;
                        }
                        var notPredicted = organicBody.OrganicScanItems.FirstOrDefault(x => x.GenusLocalised == "Not Predicted");
                        if (notPredicted is not null)
                        {
                            notPredicted.UpdateFromScan(scanOrganic, scanOrganic.Longitude, scanOrganic.Latitude);
                            TriggerBioUpdatedIfLive(notPredicted, true);
                            break;
                        }
                        var newBodyBio = new OrganicScanItem(scanOrganic, organicBody, scanOrganic.Longitude, scanOrganic.Latitude);
                        organicBody.OrganicScanItems.Add(newBodyBio);
                        TriggerBioUpdatedIfLive(newBodyBio);
                        break;
                    }
                    var newBio = new OrganicScanItem(scanOrganic, organicBody, scanOrganic.Longitude, scanOrganic.Latitude);
                    organicBody.OrganicScanItems = [newBio];
                    TriggerBioUpdatedIfLive(newBio);
                    break;
                case SellExplorationDataEvent.SellExplorationDataEventArgs sellData:
                    foreach (string cartoSystem in sellData.Systems)
                    {
                        var knownCarto = systems.FirstOrDefault(x => x.Value.Name.Equals(cartoSystem, StringComparison.OrdinalIgnoreCase)).Value;

                        if (knownCarto is null)
                        {
                            //Ignore if we don't know about it, likely scanned before history age setting
                            continue;
                        }

                        knownCarto.MarkBodiesSold();
                    }
                    if (IsLive)
                        CartoDataSold.Invoke(this, EventArgs.Empty);
                    break;
                case MultiSellExplorationDataEvent.MultiSellExplorationDataEventArgs multiSell:
                    foreach (var cartoSystem in multiSell.Discovered)
                    {
                        var knownCarto = systems.FirstOrDefault(x => x.Value.Name.Equals(cartoSystem.SystemName, StringComparison.OrdinalIgnoreCase)).Value;

                        if (knownCarto is null)
                        {
                            //Ignore if we don't know about it, likely scanned before history age setting
                            continue;
                        }

                        knownCarto.MarkBodiesSold();
                    }
                    if (IsLive)
                        CartoDataSold.Invoke(this, EventArgs.Empty);
                    break;
                case SellOrganicDataEvent.SellOrganicDataEventArgs sellOrganic:
                    var unsoldExo = systems.Values.Where(x => x.HasUnsoldExo(settings.ExoViewSettings.IgnoredExoDate))
                                                  .SelectMany(x => x.Bodies.Values)
                                                  .Where(x => x.HasUnsoldExo(settings.ExoViewSettings.IgnoredExoDate))
                                                  .SelectMany(x => x.OrganicScanItems ?? [])
                                                  .Where(x => x.DataState == DataState.Unsold)
                                                  .ToList();

                    foreach (var organic in sellOrganic.BioData)
                    {
                        var bio = unsoldExo.FirstOrDefault(x => x.Variants.Exists(v => string.Equals(v.VariantCodex, organic.Variant, StringComparison.InvariantCultureIgnoreCase)) 
                                        && x.ScanStage == OrganicScanStage.Analyse);

                        if (bio is not null)
                        {
                            bio.DataState = DataState.SoldFSS;
                            unsoldExo.Remove(bio);
                            continue;
                        }

                        bio = unsoldExo.FirstOrDefault(x => string.Equals(x.SpeciesCodex, organic.Species, StringComparison.InvariantCultureIgnoreCase) 
                                        && x.ScanStage == OrganicScanStage.Analyse);

                        if (bio is not null)
                        {
                            bio.DataState = DataState.SoldFSS;
                            unsoldExo.Remove(bio);
                            continue;
                        }
                    }

                    if (!IsLive)
                        break;

                    OnBioDataSold.Invoke(this, EventArgs.Empty);
                    break;
                case ShipTargetedEvent.ShipTargetedEventArgs shipTargeted:

                    if (shipTargeted.ScanStage != 3)
                        break;

                    var pilotName = shipTargeted.PilotName_Localised ?? shipTargeted.PilotName;

                    if (string.IsNullOrEmpty(pilotName))
                    {
                        return;
                    }

                    if (string.IsNullOrEmpty(shipTargeted.Power) && shipTargeted.Bounty <= 0)
                    {
                        break;
                    }

                    var targetType = TargetType.None;

                    if (string.IsNullOrEmpty(shipTargeted.Power) == false && string.Equals(shipTargeted.Power, commanderPower) == false)
                    {
                        targetType |= TargetType.Enemy;
                    }

                    if (shipTargeted.Bounty > 0)
                    {
                        targetType |= TargetType.Wanted;
                    }

                    if (targetType == TargetType.None)
                    {
                        break;
                    }

                    if (IsLive)
                        notificationService.ShowShipTargetedNotification(pilotName, EliteHelpers.ConvertShipName(shipTargeted.Ship), targetType, shipTargeted.Bounty, shipTargeted.Faction, shipTargeted.Power);
                    break;
                case SellShipOnRebuyEvent.SellShipOnRebuyEventArgs sellOnRebuy:
                    var soldrebuyShip = commandersShips.FirstOrDefault(x => x.Value.ShipId == sellOnRebuy.SellShipID);
                    var removed = commandersShips.Remove(sellOnRebuy.SellShipID);
                    if (IsLive && removed)
                    {
                        ShipChangedEvent?.Invoke(this, soldrebuyShip.Value);
                    }
                    break;
                case ShipyardSellEvent.ShipyardSellEventArgs shipyardSell:
                    var soldShip = commandersShips.FirstOrDefault(x => x.Value.ShipId == shipyardSell.SellShipID);
                    var shipRemoved = commandersShips.Remove(shipyardSell.SellShipID);
                    if (IsLive && shipRemoved)
                    {
                        ShipChangedEvent?.Invoke(this, soldShip.Value);
                    }
                    break;
                case SupercruiseEntryEvent.SupercruiseEntryEventArgs:
                    onFoot = false;
                    ParkedShipPin = null;
                    ClearAllVehiclePins();
                    break;
                case SynthesisEvent.SynthesisEventArgs synthesisEventArgs:
                    if (CurrentShipInfo == null)
                        break;
                    if (CurrentShipInfo.ProcessSynth(synthesisEventArgs) && IsLive)
                    {
                        ShipStatsUpdated?.Invoke(this, CurrentShipInfo);
                    }
                    break;
                case TouchdownEvent.TouchdownEventArgs touchdownEventArgs:
                    if (touchdownEventArgs.OnPlanet && !touchdownEventArgs.Taxi)
                    {
                        if (HasValidCoords(touchdownEventArgs.Latitude, touchdownEventArgs.Longitude))
                        {
                            latitude = touchdownEventArgs.Latitude;
                            longitude = touchdownEventArgs.Longitude;
                        }

                        if (HasValidCoords(latitude, longitude))
                        {
                            // Touchdown while Nomad is deployed places/updates the Nomad pin instead of the Ship pin
                            if (_nomadId > 0)
                                ParkedNomadPin = new RadarVehiclePin(latitude, longitude, "NOMAD");
                            else
                                ParkedShipPin = new RadarVehiclePin(latitude, longitude, "SHIP");
                        }
                    }
                    break;
                case UndockedEvent.UndockedEventArgs:
                    CurrentMarketID = 0;
                    currentStation = null;
                    UpdateCurrentBody_Station(CurrentBody?.BodyName);
                    break;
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
                if (ParkedShipPin != null) RadarVehiclePinUpdated.Invoke(this, ParkedShipPin);
                if (ParkedSrvPin != null) RadarVehiclePinUpdated.Invoke(this, ParkedSrvPin);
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

        private void GetShipCargo()
        {
            var cargo = journalManager.GetCargo();

            if (cargo != null && cargo.Vessel.Equals("Ship", StringComparison.OrdinalIgnoreCase) && CurrentShipInfo != null)
            {
                CurrentShipInfo.Cargo = [.. cargo.Inventory.Select(x =>
                        {
                            return new ShipCargo((string.IsNullOrEmpty(x.Name_Localised) ? x.Name : x.Name_Localised).ToTitleCase(), x.Count);
                        })];

                if (CurrentShipCargo != null)
                {
                    ShipCargoUpdatedEvent?.Invoke(this, CurrentShipInfo);
                }
            }
        }

        private void ProcessFSSSignal(FSSSignalDiscoveredEvent.FSSSignalDiscoveredEventArgs fss)
        {
            if ((!string.Equals("Outpost", fss.SignalType) || fss.IsStation == false) && string.IsNullOrEmpty(fss.SignalName))
                return;

            switch (fss.SignalType)
            {
                case "FleetCarrier":
                    var id = fss.SignalName.Split(' ').Last();

                    if (carrierNames.ContainsKey(id))
                    {
                        carrierNames[id] = fss.SignalName;
                        return;
                    }

                    _ = carrierNames.TryAdd(id, fss.SignalName);
                    break;
                case "SquadronCarrier":
                    var ids = fss.SignalName.Split('|').Last().Trim();

                    if (carrierNames.ContainsKey(ids))
                    {
                        carrierNames[ids] = fss.SignalName;
                        return;
                    }

                    _ = carrierNames.TryAdd(ids, fss.SignalName);
                    break;

                case "StationAsteroid":
                case "StationBernalSphere":
                case "StationCoriolis":
                case "StationDodec":
                case "StationMegaShip":
                case "StationONeilCylinder":
                case "StationONeilOrbis":
                    if (stationTypes.ContainsKey(fss.SignalName))
                        return;

                    stationTypes.TryAdd(fss.SignalName, EliteJournalReaderHelpers.FSSStationTypeToName(fss.SignalType));
                    break;
                case "Outpost":
                    if (stationTypes.ContainsKey(fss.SignalName))
                        return;

                    stationTypes.TryAdd(fss.SignalName, "Outpost");
                    break;

            }
        }

        private void SetNavRoute(NavigationRoute? route)
        {
            if (route == null)
            {
                currentRoute.Clear();
                CurrentRouteChanged?.Invoke(this, currentRoute);
                return;
            }

            var routeSystems = new List<StarSystem>();

            foreach (var routeSys in route.Route)
            {
                if (systems.TryGetValue(routeSys.SystemAddress, out var system))
                {
                    system.UpdateFromNavRoute(routeSys);
                    routeSystems.Add(system);
                    continue;
                }
                var newSystem = new StarSystem(routeSys);
                systems.TryAdd(newSystem.Address, newSystem);
                routeSystems.Add(newSystem);
            }
            currentRoute = routeSystems;
            CurrentRouteChanged?.Invoke(this, currentRoute);
        }

        private void UpdateShips(LoadoutEvent.LoadoutEventArgs loadout)
        {
            if (commandersShips.TryGetValue(loadout.ShipID, out ShipInfo? value))
            {
                value.Update(loadout);
                CurrentShipInfo = value;
                return;
            }

            var ship = new ShipInfo(loadout);
            CurrentShipInfo = ship;
            commandersShips.TryAdd(loadout.ShipID, ship);
        }

        private void UpdateMarkets(StationMarket? market)
        {
            if (market != null)
            {
                CurrentMarket = market.Clone();
                if (CurrentMarket != null)
                    CurrentMarket.StationName = CurrentBody_Station ?? market.StationName;
                MarketEvent?.Invoke(this, CurrentMarket);

                var watched = WatchedMarkets.FirstOrDefault(x => x.MarketID == market.MarketID);

                if (watched != null)
                {
                    watched.UpdatePurchaseOrders(market);
                    WatchedMarketUpdated?.Invoke(this, watched);
                }
            }
        }

        private string CheckForCarrierNames(string stationType, string stationName, ulong marketId)
        {
            if (stationType == "FleetCarrier" && carrierNames.TryGetValue(stationName, out var carrierName))
            {
                if (carrierNamesByMarketID.ContainsKey(marketId))
                {
                    carrierNamesByMarketID[marketId] = carrierName;
                    return carrierName;
                }

                carrierNamesByMarketID.TryAdd(marketId, stationName);
            }
            return stationName;
        }

        #region Watched Markets
        public void AddRemoveWatchedMarket(ulong marketId)
        {
            var known = WatchedMarkets.FirstOrDefault(x => x.MarketID == marketId);

            if (known != null)
            {
                databaseProvider.RemoveWatchedMarket(known, settings.SelectedCommanderID);
                WatchedMarkets.Remove(known);
                WatchedMarketsUpdated?.Invoke(this, new(MarketStatus.Removed, known));
                return;
            }

            if (CurrentMarket != null && marketId == CurrentMarket.MarketID)
            {
                known = new WatchedMarket(CurrentMarket);
                databaseProvider.AddWatchedMarket(known, settings.SelectedCommanderID);
                WatchedMarkets.Add(known);
                WatchedMarketsUpdated?.Invoke(this, new(MarketStatus.Added, known));
            }
        }
        #endregion

        private void SystemNotification(string name, string[] fields)
        {
            if (IsLive == false)
                return;

            var args = new NotificationArgs(name, fields, NotificationOptions.System);
            notificationService.ShowBasicNotification(args);
        }

        private void UpdateCurrentSystem(StarSystem? starSystem)
        {
            if (CurrentSystem != null && starSystem != null && starSystem.Address == CurrentSystem.Address && !CurrentSystem.DataChanged(starSystem))
            {
                //Nothing to do here
                return;
            }

            CurrentSystem = starSystem == null ? null : AddSystem(starSystem);

            if (IsLive == false)
            {
                //No need to trigger events if parsing history
                return;
            }

            if (CurrentSystem != null)
                foreach (var body in CurrentSystem.Bodies.Values)
                    body.GetExoPredictions(DateTime.UtcNow, codexStore);
            CurrentSystemChanged?.Invoke(this, CurrentSystem);
        }

        private StarSystem AddSystem(StarSystem starSystem)
        {
            if (systems.TryGetValue(starSystem.Address, out var system))
            {
                system.UpdateSystem(starSystem);
                return system;
            }

            systems.TryAdd(starSystem.Address, starSystem);
            return starSystem;
        }

        private void UpdateCurrentBody_Station(string? text)
        {
            if (string.IsNullOrEmpty(text) == false)
            {
                text = text.Replace("$EXT_PANEL_ColonisationShip;", "Colonisation Ship -");
            }
            CurrentBody_Station = text;
            if (IsLive)
                CurrentBody_StationChanged?.Invoke(this, CurrentBody_Station);
        }

        private void AddFactions(IEnumerable<Faction>? factions)
        {
            if (factions != null && factions.Any())
            {
                foreach (var faction in factions)
                {
                    this.factions.TryAdd(faction.Name, new(faction.Name, faction.Government, faction.Allegiance));
                }
            }
        }

        public void IgnoreAllBounties()
        {
            foreach (var bounty in bountiesManager.GetBounties())
            {
                bountiesManager.AddIgnoredBounty(settings.SelectedCommanderID, bounty.FactionName);
            }
            FireBountiesChangedIfLive();
        }

        public void AddIgnoredBountyFaction(string factionName)
        {
            bountiesManager.AddIgnoredBounty(settings.SelectedCommanderID, factionName);
            FireBountiesChangedIfLive();
        }

        public void RemoveIgnoreBountyFaction(string factionName)
        {
            bountiesManager.RemovedIgnoreBounty(settings.SelectedCommanderID, factionName);
            FireBountiesChangedIfLive();
        }

        public List<BountyClaims> GetBounties()
        {
            return bountiesManager.GetBounties();
        }

        private void FireBountiesChangedIfLive()
        {
            if (IsLive)
            {
                BountiesUpdated?.Invoke(this, EventArgs.Empty);
            }
        }

        public Tuple<IEnumerable<MaterialTrader>, IEnumerable<MaterialTrader>, IEnumerable<MaterialTrader>> GetNearestTraders()
        {
            //This should never happen if we have any logs
            if (CurrentSystem == null)
                return Tuple.Create(Enumerable.Empty<MaterialTrader>(), Enumerable.Empty<MaterialTrader>(), Enumerable.Empty<MaterialTrader>());

            return materialTraderService.GetNearestTraders(CurrentSystem.Position);
        }

        public void UpdateColonisationWishListItem(ColonisationBuildWishListItem item)
        {
            if (colonisationWishList.ContainsKey(item.Build))
            {
                colonisationWishList[item.Build] = item.Count;

                if (item.Count <= 0)
                    colonisationWishList.Remove(item.Build);
                return;
            }

            colonisationWishList.TryAdd(item.Build, item.Count);
        }

        public NavigationRoute? GetNavRoute() => journalManager.ReadNavRouteJson(currentCommanderId);

        private SystemDestination? CurrentDestination;
        private bool onFootForNotification;
        private bool inMainShip;
        private bool inSRV;
        public void JournalManager_OnStatusFileUpdate(object? sender, StatusFileEvent e)
        {
            if (!IsLive || e.CommanderId != settings.SelectedCommanderID)
                return;
            inMainShip = e.Flags.HasFlag(StatusFlags.InMainShip);
            inSRV = e.Flags.HasFlag(StatusFlags.InSRV);
            onFootForNotification = e.Flags2.HasFlag(MoreStatusFlags.OnFoot);
            latitude = e.Latitude;
            longitude = e.Longitude;

            CheckCurrentBioRange(e);
            SurfaceStatusUpdated.Invoke(this, e);

            if (!e.Flags.HasFlag(StatusFlags.InMainShip))
                return;

            onFoot = false;
            if (e.Destination != CurrentDestination)
            {
                CurrentDestination = new(e.Destination);
                DestinationUpdated?.Invoke(this, CurrentDestination);
            }
            if (CurrentShipInfo == null)
                return;

            if (CurrentShipInfo.UpdateFromStatus(e))
                ShipStatsUpdated?.Invoke(this, CurrentShipInfo);
        }

        internal async Task<(bool systemUpdated, bool bodiesUpdated)> UpdateSystemFromAPIDump(StarSystem starSystem)
        {
            var apiSystem = await spanshClient.GetSystemDump(starSystem.Address);
            if (apiSystem == null || apiSystem.System == null)
            {
                return (false, false);
            }

            var ret = starSystem.UpdateFromSpanshDump(apiSystem.System);

            if (IsLive)
            {
                if (ret.systemUpdated)
                    SystemUpdated?.Invoke(this, new(JournalTypeEnum.Unknown, starSystem));
                if (ret.bodiesUpdated)
                    SystemBodiesUpdated?.Invoke(this, starSystem);
            }
            return ret;
        }
        internal async Task<(bool systemUpdated, bool bodiesUpdated)> UpdateSystemFromAPI(StarSystem starSystem)
        {
            var apiSystem = await spanshClient.GetSpanshSystem(starSystem.Address);
            starSystem.LastAPICheck = DateTime.UtcNow;
            if (apiSystem == null || apiSystem.System == null)
            {
                return (false, false);
            }

            var ret = starSystem.UpdateFromSpansh(apiSystem.System);

            if (IsLive)
            {
                if (ret.systemUpdated)
                    SystemUpdated?.Invoke(this, new(JournalTypeEnum.Unknown, starSystem));
                if (ret.bodiesUpdated)
                    SystemBodiesUpdated?.Invoke(this, starSystem);
            }
            return ret;
        }

        internal void CheckRoute()
        {
            if (IsLive && currentRoute != null && currentRoute.Count > 0)
            {
                CurrentRouteChanged?.Invoke(this, currentRoute);
                return;
            }
            var route = journalManager.ReadNavRouteJson(settings.SelectedCommanderID);

            if (route == null || route.Route.Any() == false)
            {
                SetNavRoute(null);
                return;
            }
            SetNavRoute(route);
        }


        private void FireBodyUpdated(JournalTypeEnum type, SystemBody body)
        {
            if (!IsLive)
                return;

            BodyUpdated?.Invoke(this, new(type, body));
        }

        #region Carto
        internal ulong GetEstimatedBaseCartoValue()
        {
            var ret = 0Ul;
            foreach (var system in systems.Values)
            {
                if (system.Address == CurrentSystem?.Address
                    || !system.HasBodyScansAfterDate(settings.ExplorationViewSettings.IgnoredCartoDate)
                    || ignoredCartoSystems.ContainsKey(system.Address))
                    continue;
                ret += system.GetCommanderCartoValue(settings.ExplorationViewSettings.IgnoredCartoDate);
            }

            return ret;
        }

        internal List<StarSystem> GetUnsoldCartoSystems()
        {
            var ret = systems.Values.Where(system => !ignoredCartoSystems.ContainsKey(system.Address) && system.HasUnsold && system.GetCommanderCartoValue(settings.ExplorationViewSettings.IgnoredCartoDate) > 0);

            return [.. ret];
        }

        internal List<StarSystem> GetSoldCartoSystems()
        {
            var ret = systems.Values.Where(x => x.HasSold);

            return [.. ret];
        }

        internal List<StarSystem> GetLostCartoSystems()
        {
            var ret = systems.Values.Where(x => x.HasLost);

            return [.. ret];
        }
        #endregion

        #region Exo 
        internal long GetEstimatedBaseExoValue()
        {
            return systems.Values.Where(x => x.Address != CurrentSystem?.Address && x.HasUnsoldExo(settings.ExoViewSettings.IgnoredExoDate))
                                 .SelectMany(x => x.Bodies.Values)
                                 .Where(x => x.HasUnsoldExo(settings.ExoViewSettings.IgnoredExoDate))
                                 .SelectMany(x => x.OrganicScanItems ?? [])
                                 .Where(x => x.ScanTime >= settings.ExoViewSettings.IgnoredExoDate && x.DataState == DataState.Unsold)
                                 .Sum(x => x.TotalValue);           
        }
        public List<StarSystem> GetSystemsWithExoData()
        {
            return [.. systems.Values.Where(x => x.HasScannedExo)];
        }

        private void TriggerBioUpdatedIfLive(OrganicScanItem knownBio, bool fromCodex = false)
        {
            if (!fromCodex)
                SetCurrentBio(knownBio);

            if (IsLive == false)
                return;
            knownBio.Body.UpdateBioMinMaxValue();
            OnBioDataUpdated?.Invoke(this, knownBio);

            if (fromCodex && onFootForNotification || knownBio.Info is null)
                return;
            notificationService.ShowExoBioNotification(knownBio);

        }

        private void CheckCurrentBioRange(StatusFileEvent e)
        {
            if (!IsLive)
                return;
            if (string.IsNullOrEmpty(e.BodyName))
            {
                CurrentBioItem = null;
                return;
            }

            if (CurrentBioItem?.Info is null || CurrentBioItem.ScanStage <= OrganicScanStage.Codex)
                return;

            var colonyRange = CurrentBioItem.Info.ColonyRange;

            foreach (var scan in CurrentBioItem.ScanLocations)
            {
                scan.Distance = MathsHelpers.DistanceBetweenLongLats(scan.Latitude, scan.Longitude, e.Latitude, e.Longitude, e.PlanetRadius);

                var newState = scan.Distance >= colonyRange ? ScanNotificationState.FarEnough : ScanNotificationState.TooClose;

                scan.DistanceState = newState;
            }

            if (!settings.ExoViewSettings.NotificationOptions.HasFlag(ExoNotificationOptions.Distance))
                return;

            var locations = CurrentBioItem.ScanLocations.Where(x => x.ScanStage > OrganicScanStage.Codex);

            if (locations.All(x => x.HasPos && x.DistanceState == ScanNotificationState.FarEnough)
                && CurrentBioItem.NotificationState == ScanNotificationState.TooClose)
            {
                CurrentBioItem.NotificationState = ScanNotificationState.FarEnough;
                notificationService.ShowExoBioNotification(CurrentBioItem, "Minimum Distance Travelled");
                return;
            }

            if (locations.Any(x => x.HasPos && x.DistanceState == ScanNotificationState.TooClose)
                && CurrentBioItem.NotificationState == ScanNotificationState.FarEnough)
            {
                CurrentBioItem.NotificationState = ScanNotificationState.TooClose;
                notificationService.ShowExoBioNotification(CurrentBioItem, "Moved Too Close To Scans");
            }
        }

        private void SetCurrentBio(OrganicScanItem scanItem)
        {
            if (scanItem.ScanStage == OrganicScanStage.Analyse)
            {
                CurrentBioItem = null;
                return;
            }
            //If we've scanned something new without finishing the last item
            //then clear the scan locations
            if (CurrentBioItem != scanItem && CurrentBioItem?.ScanStage < OrganicScanStage.Analyse)
            {
                CurrentBioItem.ScanLocations.RemoveAll(x => x.ScanStage >= OrganicScanStage.Codex);
                CurrentBioItem.NotificationState = ScanNotificationState.TooClose;
            }
            CurrentBioItem = scanItem;
        }
        #endregion

        #region Ignored Systems Methods
        internal bool AddIngoredCartoSystem(StarSystemVM vm)
        {
            if (ignoredCartoSystems.TryAdd(vm.Address, vm.Name))
            {
                databaseProvider.AddIgnoreSystem(vm.Address, vm.Name, settings.SelectedCommanderID);
                return true;
            }

            return false;
        }

        internal bool RemoveIgnoredCartoSystem(IgnoredSystemVM vm)
        {
            if (ignoredCartoSystems.ContainsKey(vm.Address))
            {
                ignoredCartoSystems.Remove(vm.Address);
                databaseProvider.RemoveIgnoreSystem(vm.Address, settings.SelectedCommanderID);
                return true;
            }

            return false;
        }

        internal List<IgnoredSystem> GetIgnoredSystems()
        {
            return databaseProvider.GetIgnoredCartoSystems(settings.SelectedCommanderID);
        }
        #endregion
    }
}
