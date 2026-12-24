using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.Colonisation.Builds;
using ODEliteTracker.Models.FleetCarrier;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Market;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Models.Ship;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODEliteTracker.ViewModels.ModelViews.Market;
using ODEliteTracker.Extensions;
using ODMVVM.Commands;
using ODMVVM.Extensions;
using ODMVVM.Helpers;
using ODMVVM.Services.MessageBox;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using ODMVVM.SharedInstance;

namespace ODEliteTracker.ViewModels
{
    public enum ColonisationSelectedTab
    {
        SelectedDepot = 0,
        ShoppingList = 1,
        MarketWatchlist = 2,
        BuildTotals = 3,
        BuildWishlist = 4,
        BuildStats = 5,
        ConstructionTotals = 6,
        RoutePlanner = 7,
        RouteFinder = 8,
    }

    public sealed class ColonisationViewModel : ODViewModel
    {
        public override string ToString()
        {
            return Loc.Get("Colonisation Tracker");
        }

        public ColonisationViewModel(ColonisationStore colonisationStore,
                                     SharedDataStore sharedDataStore,
                                     FleetCarrierDataStore fcDataStore,
                                     SettingsStore settings,
                                     NotificationService notification,
                                     PopOutService popOutService,
                                     ISharedInstancePool pool,
                                     BuildStatsHelper buildStatsHelper,
                                     MarketWatchListController watchlistController)
        {
            this.colonisationStore = colonisationStore;
            this.sharedData = sharedDataStore;
            this.fcDataStore = fcDataStore;
            this.settings = settings;
            this.notification = notification;
            this.popOutService = popOutService;
            routePlannerLease = pool.Acquire<ColonisationRoutePlannerViewModel>();
            routePlanner = routePlannerLease.Instance;
            //Must come before subscribing to the stores so the shared depots are updated first
            depotsLease = pool.Acquire<ColonisationDepotsContainer>();
            depotsContainer = depotsLease.Instance;
            this.watchlistController = watchlistController;
            this.colonisationStore.StoreLive += OnStoreLive;
            this.colonisationStore.DeliveriesUpdated.Subscribe(OnDeliveriesUpdated);
            depotsContainer.DepotsChanged.Subscribe(OnDepotsChanged);
            depotsContainer.DepotAdded.Subscribe(OnDepotAdded);
            depotsContainer.DepotUpdated.Subscribe(OnDepotUpdated);
            depotsContainer.ShoppingListUpdated.Subscribe(OnShoppingListUpdated);
            this.colonisationStore.NewCommanderSystem += OnNewCommanderSystem;
            this.colonisationStore.ReleaseCommanderSystem += OnReleaseCommandSystem;

            this.sharedData.MarketEvent += OnMarketEvent;
            this.sharedData.ShipChangedEvent += OnShipChanged;
            this.sharedData.ShipCargoUpdatedEvent += OnCargoUpdated;
            this.sharedData.CurrentSystemChanged += OnCurrentSystemChanged;

            this.sharedData.StoreLive += OnSharedDataLive;
            ColonisationBuildTotals = new(this.fcDataStore, this.sharedData, buildStatsHelper);

            this.watchlistController.RecheckMarket += OnWatchlistRecheckMarket;
            this.watchlistController.UpdateWatchListMarket += OnUpdateWatchlistMarket;
            if (this.sharedData.IsLive)
            {
                OnSharedDataLive(null, true);
            }

            SetSelectedDepotCommand = new ODRelayCommand<ConstructionDepotVM?>(SetSelectedDepot);
            SetSelectedCommanderSystemCommand = new ODRelayCommand<CommanderSystemVM?>(SetSelectedCommanderSystem);
            SetActiveStateCommand = new ODRelayCommand<ConstructionDepotVM>(SetDepotActiveState);
            CreatePostCommand = new ODRelayCommand<ColonisationPostType>(CreatePost);
            SetClipboardCommand = new ODRelayCommand<string>(CopyToClipboard);
            AddShoppingListCommand = new ODRelayCommand<ConstructionDepotVM?>(OnAddShoppingList);

            OpenPopOut = new ODRelayCommand<Type>(OnOpenPopOut);
            SelectBuild = new ODRelayCommand<ColonisationBuild>(OnSetBuildType);
            AddSelectedToWishList = new ODRelayCommand(OnAddSelectedBuildToWishList);
            RemoveSelectedFromWishList = new ODRelayCommand(OnRemoveSelectedFromWishList);
            AddBuildToWishList = new ODRelayCommand<ColonisationBuild>(OnAddBuildToWishList);
            RemoveBuildFromWishList = new ODRelayCommand<ColonisationBuild>(OnRemoveBuildFromWishList);
            AssetFilterCommand = new ODRelayCommand<AssetFilter>(OnSetAssetFilter);

            if (colonisationStore.IsLive)
            {
                OnStoreLive(null, true);
            }

            this.fcDataStore.SwitchableCarrierStockUpdated += OnCarrierStockUpdated;
            this.fcDataStore.StoreLive += OnFcStoreLive;

            if (fcDataStore.IsLive)
            {
                OnFcStoreLive(null, true);
            }

            this.settings.ColonisationSettings.CommoditySortingChanged += ColonisationSettings_CommoditySortingChanged;
        }

        private void OnUpdateWatchlistMarket(object? sender, WatchedMarketVM e)
        {
            if (SelectedDepotTab != ColonisationSelectedTab.MarketWatchlist || watchlistController.SelectedWatchedMarket == null)
                return;

            UpdateCurrentMarketDemandForWatched(e);
            OnPropertyChanged(nameof(EstimatedTrips));
        }

        private void OnWatchlistRecheckMarket(object? sender, EventArgs e)
        {
            CheckMarket();
        }

        public override void Dispose()
        {
            this.colonisationStore.StoreLive -= OnStoreLive;
            this.colonisationStore.DeliveriesUpdated.Unsubscribe(OnDeliveriesUpdated);
            depotsContainer.DepotsChanged.Unsubscribe(OnDepotsChanged);
            depotsContainer.DepotAdded.Unsubscribe(OnDepotAdded);
            depotsContainer.DepotUpdated.Unsubscribe(OnDepotUpdated);
            depotsContainer.ShoppingListUpdated.Unsubscribe(OnShoppingListUpdated);
            this.colonisationStore.NewCommanderSystem -= OnNewCommanderSystem;
            this.colonisationStore.ReleaseCommanderSystem -= OnReleaseCommandSystem;

            this.sharedData.MarketEvent -= OnMarketEvent;
            this.sharedData.ShipChangedEvent -= OnShipChanged;
            this.sharedData.ShipCargoUpdatedEvent -= OnCargoUpdated;
            this.sharedData.CurrentSystemChanged -= OnCurrentSystemChanged;
            this.sharedData.StoreLive -= OnSharedDataLive;

            this.fcDataStore.SwitchableCarrierStockUpdated -= OnCarrierStockUpdated;
            this.fcDataStore.StoreLive -= OnFcStoreLive;

            this.settings.ColonisationSettings.CommoditySortingChanged -= ColonisationSettings_CommoditySortingChanged;

            this.watchlistController.RecheckMarket -= OnWatchlistRecheckMarket;
            this.watchlistController.UpdateWatchListMarket -= OnUpdateWatchlistMarket;

            routePlanner.WarnIfUnsaved();
            routePlannerLease.Dispose();
            depotsLease.Dispose();
        }

        #region Private fields
        private readonly ColonisationStore colonisationStore;
        private readonly SharedDataStore sharedData;
        private readonly FleetCarrierDataStore fcDataStore;
        private readonly SettingsStore settings;
        private readonly NotificationService notification;
        private readonly PopOutService popOutService;
        private readonly InstanceLease<ColonisationRoutePlannerViewModel> routePlannerLease;
        private readonly ColonisationRoutePlannerViewModel routePlanner;
        private readonly InstanceLease<ColonisationDepotsContainer> depotsLease;
        private readonly ColonisationDepotsContainer depotsContainer;
        private readonly MarketWatchListController watchlistController;
        #endregion

        #region Commands
        public ICommand SetSelectedDepotCommand { get; }
        public ICommand SetActiveStateCommand { get; }
        public ICommand SetSelectedCommanderSystemCommand { get; }
        public ICommand CreatePostCommand { get; }
        public ICommand SetClipboardCommand { get; }
        public ICommand AddShoppingListCommand { get; }
        public ICommand OpenPopOut { get; }
        public ICommand SelectBuild { get; }
        public ICommand AddSelectedToWishList { get; }
        public ICommand RemoveSelectedFromWishList { get; }
        public ICommand AddBuildToWishList { get; }
        public ICommand RemoveBuildFromWishList { get; }
        public ICommand AssetFilterCommand { get; }
        #endregion

        #region Public properties
        public MarketWatchListController WatchListController => watchlistController;
        public ColonisationRoutePlannerViewModel RoutePlanner => routePlanner;
        public override bool IsLive { get => colonisationStore.IsLive; }
        public GridSize ColonisationGridSize => settings.ColonisationSettings.ColonisationGridSize;

        public string ActiveButtonText
        {
            get
            {
                if (selectedDepot == null)
                    return string.Empty;

                return selectedDepot.Inactive ? Loc.Get("Set Active") : Loc.Get("Set Inactive");
            }
        }

        public bool CarrierSelect
        {
            get
            {
                return fcDataStore.SwitchableCarrierType switch
                {
                    CarrierType.Personal => false,
                    CarrierType.Squadron => true,
                    _ => false,
                };
            }
            set
            {
                fcDataStore.SwitchableCarrierType = value ? CarrierType.Squadron : CarrierType.Personal;
                OnPropertyChanged();
            }
        }

        public CommoditySorting CommoditySorting
        {
            get => settings.ColonisationSettings.ColonisationCommoditySorting;
            set
            {
                settings.ColonisationSettings.ColonisationCommoditySorting = value;
                OnPropertyChanged(nameof(SelectedDepotResources));
                OnPropertyChanged(nameof(CurrentMarketItems));
            }
        }

        public CommoditySorting ShoppingListCommoditySorting
        {
            get => settings.ColonisationSettings.ShoppingListSorting;
            set
            {
                settings.ColonisationSettings.ShoppingListSorting = value;
                OnPropertyChanged(nameof(ShoppingListResources));
            }
        }

        public BuildItemSorting BuildItemSorting
        {
            get => settings.ColonisationSettings.BuildTotalSorting;
            set
            {
                settings.ColonisationSettings.BuildTotalSorting = value;
                ColonisationBuildTotals.SortLists(value);
            }
        }

        public ColonisationBuild SelectedBuild
        {
            get => settings.ColonisationSettings.SelectedBuild;
            set => settings.ColonisationSettings.SelectedBuild = value;
        }

        private ConstructionDepotVM? activeSelectedDepot;
        private ConstructionDepotVM? inactiveSelectedDepot;
        private ulong commanderSelectedSystem = 0;

        private int tabIndex;
        public int TabIndex
        {
            get => tabIndex;
            set
            {
                tabIndex = value;
                if (tabIndex == 0)
                    SelectedDepot = ActiveDepots.FirstOrDefault(x => x == activeSelectedDepot) ?? SelectedDepot;
                if (tabIndex == 1)
                    SelectedDepot = InactiveDepots.FirstOrDefault(x => x == inactiveSelectedDepot) ?? SelectedDepot;
                if (tabIndex == 2)
                    SelectedDepot = CommanderSystems.FirstOrDefault(x => x.SystemAddress == commanderSelectedSystem)?.Depots.FirstOrDefault() ?? SelectedDepot;

                OnPropertyChanged(nameof(TabIndex));
            }
        }

        public string EstimatedTrips
        {
            get
            {

                if (currentShip == null || currentShip.CargoCapacity <= 0)
                    return "∞";

                var capacity = currentShip.CargoCapacity;
                switch (SelectedDepotTab)
                {
                    case ColonisationSelectedTab.SelectedDepot:
                        if (selectedDepot == null)
                            return string.Empty;
                        return Loc.Format($"Estimated Trips {Math.Ceiling((double)selectedDepot.Resources.Sum(x => x.RemainingCount) / capacity):N0}");
                    case ColonisationSelectedTab.ShoppingList:
                        if (ShoppingList == null || ShoppingList.Depots.Count == 0)
                            return string.Empty;
                        return Loc.Format($"Estimated Trips {Math.Ceiling((double)ShoppingList.Resources.Sum(x => x.RemainingCount) / capacity):N0}");
                    case ColonisationSelectedTab.MarketWatchlist:
                        if (WatchListController.SelectedWatchedMarket == null || WatchListController.WatchedMarkets.Count == 0)
                            return string.Empty;
                        return Loc.Format($"Estimated Trips {Math.Ceiling((double)WatchListController.SelectedWatchedMarket.Commodities.Sum(x => x.Demand) / capacity):N0}");
                    default:
                        return string.Empty;

                }
            }
        }

        public ObservableCollection<ConstructionTotalsVM> ConstructionTotals { get; } = [];
        public ConstructionDeliveredVM? Delivered7Days { get; private set; }
        public ConstructionDeliveredVM? Delivered28Days { get; private set; }
        public ConstructionDeliveredVM? Delivered6Months { get; private set; }
        public string ConstructionTotalAll { get; private set; } = "0 t";
        public ConstructionDeliveredVM? Delivered1Year { get; private set; }
        public ObservableCollection<ConstructionDepotVM> Depots => depotsContainer.Depots;
        public ColonisationShoppingList ShoppingList => depotsContainer.ShoppingList;
        public IEnumerable<ConstructionDepotVM> ActiveDepots => Depots.Where(x => x.Inactive == false);
        public IEnumerable<ConstructionDepotVM> InactiveDepots => Depots.Where(x => x.Inactive == true && x.ProgressValue < 1);

        public IEnumerable<ConstructionResourceVM>? SelectedDepotResources
        {
            get
            {
                if (SelectedDepot == null)
                    return null;

                return CommoditySorting switch
                {
                    CommoditySorting.ShowAll => SelectedDepot.Resources,
                    CommoditySorting.Category => SelectedDepot.Resources.Where(x => x.RemainingCount > 0).OrderBy(x => x.Category).ThenBy(x => x.LocalName),
                    CommoditySorting.Remaining => SelectedDepot.Resources.Where(x => x.RemainingCount > 0).OrderByDescending(x => x.RemainingCount),
                    _ => SelectedDepot.Resources.Where(x => x.RemainingCount > 0).OrderBy(x => x.LocalName),
                };
            }
        }

        public IEnumerable<ConstructionResourceVM>? ShoppingListResources
        {
            get
            {
                if (ShoppingList.Depots.Count == 0)
                    return null;

                return ShoppingListCommoditySorting switch
                {
                    CommoditySorting.ShowAll => ShoppingList.Resources,
                    CommoditySorting.Category => ShoppingList.Resources.Where(x => x.RemainingCount > 0).OrderBy(x => x.Category).ThenBy(x => x.LocalName),
                    CommoditySorting.Remaining => ShoppingList.Resources.Where(x => x.RemainingCount > 0).OrderByDescending(x => x.RemainingCount),
                    _ => ShoppingList.Resources.Where(x => x.RemainingCount > 0).OrderBy(x => x.LocalName),
                };
            }
        }

        private ConstructionResourceVM? selectedResource;
        public ConstructionResourceVM? SelectedResource
        {
            get
            {
                return selectedResource;
            }
            set
            {
                selectedResource = value;
                if (selectedResource != null)
                    TabIndex = 3;
                OnPropertyChanged(nameof(SelectedResource));
                OnPropertyChanged(nameof(Purchases));
            }
        }

        private ConstructionDepotVM? selectedDepot;
        public ConstructionDepotVM? SelectedDepot
        {
            get => selectedDepot;
            set
            {
                selectedDepot = value;
                if (selectedDepot != null)
                {
                    if (tabIndex == 0)
                        activeSelectedDepot = selectedDepot;
                    if (tabIndex == 1)
                        inactiveSelectedDepot = selectedDepot;
                }
                CheckMarket();
                OnPropertyChanged(nameof(SelectedDepot));
                OnPropertyChanged(nameof(ActiveButtonText));
                OnPropertyChanged(nameof(SelectedDepotResources));
                OnPropertyChanged(nameof(EstimatedTrips));
                if (selectedDepot != null)
                {
                    selectedResource = selectedDepot.Resources.FirstOrDefault();
                }
                OnPropertyChanged(nameof(SelectedResource));
            }
        }

        public IEnumerable<MarketPurchaseVM>? Purchases => sharedData.MarketPurchases.FirstOrDefault(x => x.Key == SelectedResource?.commodity).Value?.OrderByDescending(x => x.PurchaseDate)
                                                                                     .Select(x => new MarketPurchaseVM(x, sharedData.CurrentSystem));

        private readonly ObservableCollection<CommanderSystemVM> commanderSystems = [];
        public IEnumerable<CommanderSystemVM> CommanderSystems => commanderSystems;

        private CommanderSystemVM? selectedCommanderSystem;
        public CommanderSystemVM? SelectedCommanderSystem
        {
            get => selectedCommanderSystem;
            set
            {
                selectedCommanderSystem = value;
                if (selectedCommanderSystem != null)
                {
                    commanderSelectedSystem = selectedCommanderSystem.SystemAddress;
                    SelectedDepot = selectedCommanderSystem?.Depots.FirstOrDefault();
                }
                OnPropertyChanged(nameof(SelectedCommanderSystem));
            }
        }
        public string? CurrentSystem { get; set; }

        private StationMarketVM? currentMarket;
        public StationMarketVM? CurrentMarket
        {
            get => currentMarket;
            set
            {
                currentMarket = value;
                OnPropertyChanged(nameof(CurrentMarket));
                OnPropertyChanged(nameof(CurrentMarketItems));
            }
        }

        public IEnumerable<StationCommodityVM>? CurrentMarketItems
        {
            get
            {
                if (CurrentMarket is null)
                    return null;
                return CommoditySorting switch
                {
                    CommoditySorting.Category => CurrentMarket.ItemsForSale.Where(x => x.RequiredResource).OrderBy(x => x.Category_Localised).ThenBy(x => x.Name_Localised),
                    CommoditySorting.Name => CurrentMarket.ItemsForSale.Where(x => x.RequiredResource).OrderBy(x => x.Name_Localised),
                    CommoditySorting.Remaining => CurrentMarket.ItemsForSale.Where(x => x.RequiredResource).OrderByDescending(x => x.Required),
                    _ => CurrentMarket.ItemsForSale.OrderBy(x => x.Name_Localised),
                };
            }
        }

        private ShipInfoVM? currentShip;
        public ShipInfoVM? CurrentShip
        {
            get => currentShip;
            set
            {
                currentShip = value;
                OnPropertyChanged(nameof(CurrentShip));
            }
        }

        private string discordButtonText = Loc.Get("Create Post");
        public string DiscordButtonText
        {
            get => discordButtonText;
            set
            {
                discordButtonText = value;
                OnPropertyChanged(nameof(DiscordButtonText));
            }
        }

        public ColonisationSelectedTab SelectedDepotTab
        {
            get => (ColonisationSelectedTab)settings.ColonisationSettings.SelectedDepotTab;
            set
            {
                settings.ColonisationSettings.SelectedDepotTab = (int)value;
                CheckMarket();
                OnPropertyChanged(nameof(SelectedDepotTab));
                OnPropertyChanged(nameof(EstimatedTrips));
            }
        }

        public ColonisationBuildTotalsVM ColonisationBuildTotals { get; private set; }
        #endregion

        private void CreatePost(ColonisationPostType type)
        {
            //Single Depot
            if (SelectedDepotTab == ColonisationSelectedTab.SelectedDepot)
            {
                if (SelectedDepot is null)
                    return;

                if (type == ColonisationPostType.CSV)
                {
                    var filename = ODDialogService.SaveFileDialog(Loc.Get("Save CSV File"), $"{Loc.Get("CSV files")}|*.csv", $"{SelectedDepot.StationNameSplit}.csv");

                    if (filename != null && DiscordPostCreator.CreateDepotCSV(SelectedDepotResources) is Tuple<bool, string> tuple && tuple.Item1)
                    {
                        WriteToFile(filename, tuple);
                    }
                    return;
                }
                if (DiscordPostCreator.CreateColonisationPost(SelectedDepot, SelectedDepotResources, type))
                {
                    DiscordButtonText = Loc.Get("Post Created");
                    notification.ShowBasicNotification(new(Loc.Get("Clipboard"), [Loc.Get("Construction Post"), Loc.Get("Copied To Clipboard")], Models.Settings.NotificationOptions.CopyToClipboard));
                    Task.Delay(4000).ContinueWith(e => { DiscordButtonText = Loc.Get("Create Post"); });
                }
                return;
            }
            //Shopping List
            if (SelectedDepotTab == ColonisationSelectedTab.ShoppingList)
            {
                if (ShoppingList is null || ShoppingList.Depots.Count == 0)
                    return;

                if (type == ColonisationPostType.CSV)
                {
                    var names = ShoppingList.Depots.Select(x => x.StationNameSplit);

                    var filename = ODDialogService.SaveFileDialog(Loc.Get("Save CSV File"), $"{Loc.Get("CSV files")}|*.csv", $"{string.Join("-", names)}.csv");

                    if (filename != null && DiscordPostCreator.CreateDepotCSV(ShoppingListResources) is Tuple<bool, string> tuple && tuple.Item1)
                    {
                        WriteToFile(filename, tuple);
                    }
                    return;
                }

                if (DiscordPostCreator.CreateColonisationPost(ShoppingList, ShoppingListResources, type))
                {
                    DiscordButtonText = Loc.Get("Post Created");
                    notification.ShowBasicNotification(new(Loc.Get("Clipboard"), [Loc.Get("Construction Post"), Loc.Get("Copied To Clipboard")], Models.Settings.NotificationOptions.CopyToClipboard));
                    Task.Delay(4000).ContinueWith(e => { DiscordButtonText = Loc.Get("Create Post"); });
                }
            }
            //Build Totals
            if (SelectedDepotTab == ColonisationSelectedTab.BuildTotals)
            {
                if (type == ColonisationPostType.CSV)
                {
                    var filename = ODDialogService.SaveFileDialog(Loc.Get("Save CSV File"), $"{Loc.Get("CSV files")}|*.csv", $"{SelectedBuild}.csv");

                    if (filename != null && DiscordPostCreator.CreateBuildCsv(ColonisationBuildTotals.WishListItems) is Tuple<bool, string> tuple && tuple.Item1)
                    {
                        WriteToFile(filename, tuple);
                    }
                    return;
                }

                if (DiscordPostCreator.CreateBuildPost(SelectedBuild.GetEnumDescription(), ColonisationBuildTotals.Items, type))
                {
                    DiscordButtonText = Loc.Get("Post Created");
                    notification.ShowBasicNotification(new(Loc.Get("Clipboard"), [Loc.Get("Build Total Post"), Loc.Get("Copied To Clipboard")], Models.Settings.NotificationOptions.CopyToClipboard));
                    Task.Delay(4000).ContinueWith(e => { DiscordButtonText = Loc.Get("Create Post"); });
                }
            }
            //Build Wishlist
            if (SelectedDepotTab == ColonisationSelectedTab.BuildWishlist)
            {
                if (type == ColonisationPostType.CSV)
                {
                    var wishlistNames = ColonisationBuildTotals.WishListBuilds.Select(x => x.Build.ToString());

                    var filename = ODDialogService.SaveFileDialog(Loc.Get("Save CSV File"), $"{Loc.Get("CSV files")}|*.csv", $"{string.Join("-", wishlistNames)}.csv");

                    if (filename != null && DiscordPostCreator.CreateBuildCsv(ColonisationBuildTotals.WishListItems) is Tuple<bool, string> tuple && tuple.Item1)
                    {
                        WriteToFile(filename, tuple);
                    }
                    return;
                }


                if (DiscordPostCreator.CreateBuildPost(GetWishListBuildNames(), ColonisationBuildTotals.WishListItems, type))
                {
                    DiscordButtonText = Loc.Get("Post Created");
                    notification.ShowBasicNotification(new(Loc.Get("Clipboard"), [Loc.Get("Build Wishlist Post"), Loc.Get("Copied To Clipboard")], Models.Settings.NotificationOptions.CopyToClipboard));
                    Task.Delay(4000).ContinueWith(e => { DiscordButtonText = Loc.Get("Create Post"); });
                }
            }
        }

        private string GetWishListBuildNames()
        {
            var builds = ColonisationBuildTotals.WishListBuilds.Select(x => $"{x.BuildName} x{x.Count:N0}");

            return string.Join("\n", builds);
        }

        private static void WriteToFile(string filename, Tuple<bool, string> tuple)
        {
            try
            {
                File.WriteAllText(filename, tuple.Item2);
            }
            catch (Exception)
            {
                _ = ODDialogService.ShowNoOwner(Loc.Get("Error"), Loc.Get("Error Saving csv"));
            }
        }

        private void OnDepotsChanged(object? sender, EventArgs e)
        {
            OnPropertyChanged(nameof(ActiveDepots));
            OnPropertyChanged(nameof(InactiveDepots));
        }

        private void SetSelectedDepot(ConstructionDepotVM? vM)
        {
            SelectedDepot = vM;
        }

        private void SetDepotActiveState(ConstructionDepotVM vM)
        {
            depotsContainer.ToggleActive(vM);
            OnPropertyChanged(nameof(ActiveButtonText));
            SelectedDepot = null;
            SelectedDepot = tabIndex == 0 ? ActiveDepots.FirstOrDefault() : InactiveDepots.FirstOrDefault();
        }

        private void OnDepotAdded(object? sender, ConstructionDepotVM e)
        {
            commanderSystems.FirstOrDefault(x => x.SystemAddress == e.SystemAddress)?.Depots.AddItem(e);
            UpdateConstructionTotals();
            SelectedDepot = e;
        }

        private void OnDepotUpdated(object? sender, ConstructionDepotVM e)
        {
            UpdateConstructionTotals();
            SelectedDepot = e;
        }

        private void OnDeliveriesUpdated(object? sender, EventArgs e)
        {
            UpdateConstructionTotals();
        }

        private void OnShoppingListUpdated(object? sender, EventArgs e)
        {
            OnPropertyChanged(nameof(ShoppingListResources));
            OnPropertyChanged(nameof(EstimatedTrips));
        }

        private void UpdateConstructionTotals()
        {
            ConstructionTotals.ClearCollection();

            var sortedDict = from entry in colonisationStore.ConstructionTotals orderby entry.Key ascending select entry;

            foreach (var kvp in sortedDict)
            {
                ConstructionTotals.AddItem(new(kvp.Key, kvp.Value));
            }

            ConstructionTotalAll = $"{sortedDict.Sum(x => x.Value):N0} t";
            OnPropertyChanged(nameof(ConstructionTotalAll));

            var now = DateTime.UtcNow;
            Delivered7Days = GetDelivered(now.AddDays(-7));
            Delivered28Days = GetDelivered(now.AddDays(-28));
            Delivered6Months = GetDelivered(now.AddMonths(-6));
            Delivered1Year = GetDelivered(now.AddYears(-1));
            OnPropertyChanged(nameof(Delivered7Days));
            OnPropertyChanged(nameof(Delivered28Days));
            OnPropertyChanged(nameof(Delivered6Months));
            OnPropertyChanged(nameof(Delivered1Year));
        }

        private ConstructionDeliveredVM GetDelivered(DateTime sinceUtc)
        {
            var totals = colonisationStore.GetDeliveryTotals(sinceUtc).ToList();

            return new(totals.Aggregate(0UL, (sum, x) => sum + x.Depots), totals.Aggregate(0UL, (sum, x) => sum + x.Carriers));
        }

        private void OnSharedDataLive(object? sender, bool e)
        {
            if (this.sharedData.CurrentShipInfo != null)
                OnShipChanged(null, this.sharedData.CurrentShipInfo);
            if (this.sharedData.CurrentShipCargo != null)
                OnCargoUpdated(null, this.sharedData.CurrentShipInfo);

            ColonisationBuildTotals.OnSharedDataLive();
        }
        private void OnStoreLive(object? sender, bool e)
        {
            if (e == false)
                return;

            UpdateConstructionTotals();

            commanderSystems.ClearCollection();

            foreach (var system in colonisationStore.CommanderSystems)
            {
                var newSystem = new CommanderSystemVM(system.SystemAddress, system.SystemName);

                foreach (var depot in Depots.Where(x => x.SystemAddress == system.SystemAddress))
                {
                    newSystem.Depots.Add(depot);
                }

                commanderSystems.AddItem(newSystem);
            }

            OnPropertyChanged(nameof(ActiveDepots));
            OnPropertyChanged(nameof(InactiveDepots));
            OnPropertyChanged(nameof(ShoppingListResources));

            SelectedDepot = ActiveDepots.FirstOrDefault(x => x.MarketID == colonisationStore.LastDockedDepotID && x.SystemAddress == colonisationStore.LastDockedDepotSystemAddress)
                            ?? ActiveDepots.LastOrDefault();
            selectedCommanderSystem = commanderSystems.LastOrDefault();
            OnPropertyChanged(nameof(SelectedCommanderSystem));
            ColonisationBuildTotals.SortLists(settings.ColonisationSettings.BuildTotalSorting);
            ColonisationBuildTotals.BuildItemList(SelectedBuild);
            //The market for the build tabs needs the list above
            CheckMarket();
            OnModelLive(true);
        }

        private void OnMarketEvent(object? sender, StationMarket? e)
        {
            CheckMarket();
        }

        private void CheckMarket()
        {
            if (SelectedDepotTab == ColonisationSelectedTab.SelectedDepot && selectedDepot == null
                || SelectedDepotTab == ColonisationSelectedTab.ShoppingList && ShoppingList.Resources.Count == 0
                || sharedData.CurrentMarket == null
                //Ignore the market if it's the watched one
                || SelectedDepotTab == ColonisationSelectedTab.MarketWatchlist && watchlistController.SelectedWatchedMarket != null && sharedData.CurrentMarket.MarketID == watchlistController.SelectedWatchedMarket.MarketId)
                return;

            var market = StationMarketVM.CreateEmptyItemMarket(sharedData.CurrentMarket);

            foreach (var item in sharedData.CurrentMarket.ItemsForSale)
            {
                //Carrier market data includes items which are sold out as it doesn't cancel the sell order when you do
                //So if the stock level is 0 then we just ignore it
                if (item.Stock <= 0)
                    continue;

                //Selected Depot
                if (SelectedDepotTab == ColonisationSelectedTab.SelectedDepot && selectedDepot != null)
                {
                    var required = selectedDepot.FilteredResources.FirstOrDefault(x => x.FDEVName == item.Name && x.RemainingCount > 0);

                    if (required == null)
                        continue;
                    var commodity = new StationCommodityVM(item, true)
                    {
                        Required = required.RemainingCount
                    };

                    market.ItemsForSale.Add(commodity);
                    continue;
                }
                //Shopping List Tab
                if (SelectedDepotTab == ColonisationSelectedTab.ShoppingList && ShoppingList.Resources.Count > 0)
                {
                    var required = ShoppingList.Resources.FirstOrDefault(x => x.FDEVName == item.Name && x.RemainingCount > 0);

                    if (required == null)
                        continue;

                    var commodity = new StationCommodityVM(item, true)
                    {
                        Required = required.RemainingCount
                    };

                    market.ItemsForSale.Add(commodity);
                }
                //Market Watchlist Tab
                if (SelectedDepotTab == ColonisationSelectedTab.MarketWatchlist && watchlistController.SelectedWatchedMarket != null)
                {
                    var required = watchlistController.SelectedWatchedMarketCommodities?.FirstOrDefault(x => string.Equals(x.Name, item.Name) && x.Demand > 0);

                    if (required == null)
                        continue;

                    var commodity = new StationCommodityVM(item, true)
                    {
                        Required = required.Demand
                    };

                    market.ItemsForSale.Add(commodity);
                    continue;
                }
                //Build Totals Tab
                if (SelectedDepotTab == ColonisationSelectedTab.BuildTotals)
                {
                    var required = ColonisationBuildTotals.Items?.FirstOrDefault(x => string.Equals(x.FDEVName, item.Name));

                    if (required == null)
                        continue;

                    var commodity = new StationCommodityVM(item, true)
                    {
                        Required = required.RequiredAmount
                    };

                    market.ItemsForSale.Add(commodity);
                    continue;
                }
                //Build Wishlist Tab
                if (SelectedDepotTab == ColonisationSelectedTab.BuildWishlist)
                {
                    var required = ColonisationBuildTotals.WishListItems?.FirstOrDefault(x => string.Equals(x.FDEVName, item.Name));

                    if (required == null)
                        continue;

                    var commodity = new StationCommodityVM(item, true)
                    {
                        Required = required.RequiredAmount
                    };

                    market.ItemsForSale.Add(commodity);
                    continue;
                }
            }

            market.UpdateCarrierStock(fcDataStore.SwitchableCarrierData);

            Application.Current.Dispatcher.Invoke(() => CurrentMarket = market);
        }

        private void UpdateCurrentMarketDemandForWatched(WatchedMarketVM vm)
        {
            CurrentMarket?.UpdateWathedMarketDemands(vm);
            OnPropertyChanged(nameof(CurrentMarketItems));
        }

        private void OnShipChanged(object? sender, ShipInfo? e)
        {
            CurrentShip = e == null ? null : new(e);
            OnCargoUpdated(null, e);
            OnPropertyChanged(nameof(EstimatedTrips));
        }

        private void OnCargoUpdated(object? sender, ShipInfo? e)
        {
            if (e == null)
                return;

            if (CurrentShip == null || CurrentShip.ShipInfo != e)
            {
                OnShipChanged(sender, e);
                return;
            }
            CurrentShip.OnCargoUpdated(e.Cargo);
        }

        private void OnReleaseCommandSystem(object? sender, CommanderSystem e)
        {
            var cmdrSystem = commanderSystems.FirstOrDefault(x => x.SystemAddress == e.SystemAddress);

            if (cmdrSystem != null)
            {
                commanderSystems.RemoveItem(cmdrSystem);
                SelectedCommanderSystem = commanderSystems.LastOrDefault();
            }
        }

        private void OnNewCommanderSystem(object? sender, CommanderSystem e)
        {
            var cmdrSystem = commanderSystems.FirstOrDefault(x => x.SystemAddress == e.SystemAddress);

            if (cmdrSystem == null)
            {
                cmdrSystem = new(e.SystemAddress, e.SystemName);
                commanderSystems.AddItem(cmdrSystem);
                SelectedCommanderSystem = cmdrSystem;
            }
        }
        private void SetSelectedCommanderSystem(CommanderSystemVM? vM)
        {
            SelectedCommanderSystem = vM;
        }

        private void OnFcStoreLive(object? sender, bool e)
        {
            if (e && fcDataStore.SwitchableCarrierData != null)
            {
                OnCarrierStockUpdated(sender, fcDataStore.SwitchableCarrierData);
            }
        }

        private void OnCarrierStockUpdated(object? sender, FleetCarrier e)
        {
            ColonisationBuildTotals.OnCarrierStockUpdated(e);
            CurrentMarket?.UpdateCarrierStock(e);

            OnPropertyChanged(nameof(ShoppingListResources));
            OnPropertyChanged(nameof(SelectedDepotResources));

        }

        public void CopyToClipboard(string? value)
        {
            notification.SetClipboard(value);
        }

        private void ColonisationSettings_CommoditySortingChanged(object? sender, CommoditySorting e)
        {
            OnPropertyChanged(nameof(CommoditySorting));
            OnPropertyChanged(nameof(SelectedDepotResources));
        }

        private void OnAddShoppingList(ConstructionDepotVM? depot)
        {
            if (depot == null)
            {
                return;
            }

            depotsContainer.ToggleShoppingList(depot);
        }

        private void OnCurrentSystemChanged(object? sender, StarSystem? e)
        {
            OnPropertyChanged(nameof(Purchases));
        }

        private void OnOpenPopOut(Type type)
        {
            popOutService.OpenPopOut(type, settings.SelectedCommanderID);
        }

        private void OnSetBuildType(ColonisationBuild build)
        {
            SelectedBuild = build;
            ColonisationBuildTotals.BuildItemList(build);
            CheckMarket();
        }

        private void OnAddSelectedBuildToWishList(object? obj)
        {
            ColonisationBuildTotals.AddSelectedToWishList();
            CheckMarket();
        }

        private void OnRemoveSelectedFromWishList(object? obj)
        {
            ColonisationBuildTotals.RemoveSelectedFromWishList();
            CheckMarket();
        }

        private void OnRemoveBuildFromWishList(ColonisationBuild build)
        {
            ColonisationBuildTotals.RemoveFromWishlist(build);
            CheckMarket();
        }

        private void OnAddBuildToWishList(ColonisationBuild build)
        {
            ColonisationBuildTotals.AddToWishlist(build);
            CheckMarket();
        }

        private void OnSetAssetFilter(AssetFilter filter)
        {
            if (ColonisationBuildTotals.AssetFilter.HasFlag(filter))
            {
                ColonisationBuildTotals.AssetFilter &= ~filter;
                return;
            }

            ColonisationBuildTotals.AssetFilter |= filter;
        }
    }
}