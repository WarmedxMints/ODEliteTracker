using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODEliteTracker.Models;
using ODEliteTracker.Models.FleetCarrier;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Models.Ship;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Engineering;
using ODMVVM.Commands;
using ODMVVM.Helpers;
using ODMVVM.Helpers.Engineering;
using ODMVVM.Services.MessageBox;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels
{
    /// <param name="Id">Null for not comparing with a ship.</param>
    public sealed record WishlistShip(int? Id, string Name);

    public sealed record WishlistChoice(int Index, string Name);

    public sealed class EngineeringViewModel : ODViewModel
    {
        private readonly EngineeringDataStore engineeringStore;
        private readonly EngineeringWishlistStore wishlistStore;
        private readonly FootEngineeringDataStore footStore;
        private readonly FleetCarrierDataStore carrierStore;
        private readonly SharedDataStore sharedData;
        private readonly SettingsStore settingsStore;
        private readonly NotificationService notification;
        private readonly ShortLinkService shortLinks;

        private EngineeringWishlists wishlists = new() { Lists = [new() { Name = "Wishlist" }] };
        //Null until a commander's lists are loaded, so that the empty one above is never saved over them
        private int? commanderId;
        private bool disposed;

        public EngineeringViewModel(EngineeringDataStore engineeringStore,
                                    EngineeringWishlistStore wishlistStore,
                                    FootEngineeringDataStore footStore,
                                    FleetCarrierDataStore carrierStore,
                                    SharedDataStore sharedData,
                                    SettingsStore settingsStore,
                                    NotificationService notification,
                                    FootEngineeringViewModel foot,
                                    ShortLinkService shortLinks,
                                    SpanshClient spansh)
        {
            Foot = foot;
            this.engineeringStore = engineeringStore;
            this.wishlistStore = wishlistStore;
            this.footStore = footStore;
            this.carrierStore = carrierStore;
            this.sharedData = sharedData;
            this.settingsStore = settingsStore;
            this.notification = notification;
            this.shortLinks = shortLinks;

            AddFirstCommand = new ODRelayCommand(_ => AddFirst());
            ClearSearchCommand = new ODRelayCommand(_ => SearchText = string.Empty);
            NewListCommand = new ODRelayCommand(_ => NewList());
            DeleteListCommand = new ODRelayCommand(_ => AskDeleteList(), _ => wishlists.Lists.Count > 1 || HasItems);

            ChooseLinksCommand = new ODRelayCommand<bool>(ChooseLinks);
            ImportCommand = new ODRelayCommand(_ => ImportFromClipboard());
            ImportShipCommand = new ODRelayCommand(_ => ShowImportMessage(ImportShip()), _ => this.sharedData.CurrentShipInfo != null);
            OpenShipyardCommand = new ODRelayCommand(_ => FindShip()?.OpenShipyard(this.settingsStore.StatusBarSettings.ShipyardPreference), _ => FindShip() != null);

            CurrentShipCommand = new ODRelayCommand(_ => SelectCurrentShip(), _ => this.sharedData.CurrentShipInfo is { } ship && ship.ShipId != SelectedList.ShipId);

            engineers = [.. EngineeringRecipes.Engineers.Select(x => new EngineerVM(x, this.notification.SetClipboard))];
            Engineers = new(engineers, () => this.settingsStore.EngineeringViewSettings.EngineerList);

            ShipMaterials = new(this.notification.SetClipboard);
            Lookup = new(this.engineeringStore.GetMaterialCount, this.footStore.GetLockerCount, () => this.engineeringStore.MercCoins, this.engineeringStore.GetEngineer, AddFromLookup);
            ShipEditor = new(this.wishlistStore, this.sharedData, this.settingsStore, shortLinks, AddFromEditor);

            Brokers = new(() => this.settingsStore.EngineeringViewSettings, this.engineeringStore.MarkUnlocked, AddBroker, ShowSites,
                          spansh, this.notification.SetClipboard);
            Sites = new(() => this.settingsStore.EngineeringViewSettings, this.notification.SetClipboard);

            this.engineeringStore.StoreLive += OnStoreLive;
            this.engineeringStore.MaterialsUpdated += OnMaterialsUpdated;
            this.engineeringStore.MercCoinsUpdated += OnMaterialsUpdated;
            this.engineeringStore.EngineersUpdated += OnEngineersUpdated;
            this.engineeringStore.BrokersUpdated += OnMaterialsUpdated;
            this.footStore.LockerUpdated += OnLockerUpdated;
            this.sharedData.CurrentSystemChanged += OnCurrentSystemChanged;
            this.sharedData.ShipChangedEvent += OnShipChanged;
            this.sharedData.ShipCargoUpdatedEvent += OnShipChanged;
            this.carrierStore.PersonalCarrierStockUpdated += OnCarrierUpdated;
            this.sharedData.StoreLive += OnSharedDataLive;

            if (this.engineeringStore.IsLive)
            {
                LoadWishlists();
                UpdateEngineers();
            }
        }

        public override bool IsLive => engineeringStore.IsLive;
        /// <summary>The on foot tabs.</summary>
        public FootEngineeringViewModel Foot { get; }
        /// <summary>The ship editor tab.</summary>
        public ShipEditorViewModel ShipEditor { get; }
        /// <summary>The modifications tab.</summary>
        public EngineeringLookupVM Lookup { get; }
        /// <summary>The ship materials tab.</summary>
        public ShipMaterialsVM ShipMaterials { get; }
        /// <summary>The tech brokers tab.</summary>
        public TechBrokersVM Brokers { get; }
        /// <summary>The Guardian sites tab.</summary>
        public GuardianSitesVM Sites { get; }
        public GridSize GridSize => settingsStore.EngineeringViewSettings.GridSize;

        /// <summary>Where they are in the view's tabs.</summary>
        public const int WishlistTab = 0, ShipEditorTab = 1, TechBrokersTab = 5, GuardianSitesTab = 6;

        #region Links
        /// <summary>Asks once whether to open build links from websites. It can be changed in the settings.</summary>
        public bool AskAboutLinks => settingsStore.EngineeringViewSettings.OpenBuildLinks == null;
        public ICommand ChooseLinksCommand { get; }

        private void ChooseLinks(bool open)
        {
            if (open && !LinkRegistration.Register())
            {
                ODDialogService.ShowWithOwner(Application.Current.MainWindow, Loc.Get("Build Links"), Loc.Get("Windows didn't allow that. You can try again in the settings."));
                open = false;
            }

            //An earlier version may have registered them without asking
            if (!open)
                LinkRegistration.Remove();

            settingsStore.EngineeringViewSettings.OpenBuildLinks = open;
            OnPropertyChanged(nameof(AskAboutLinks));
        }
        #endregion

        public int SelectedTab
        {
            get => settingsStore.EngineeringViewSettings.SelectedTab;
            set
            {
                settingsStore.EngineeringViewSettings.SelectedTab = value;
                OnPropertyChanged();
            }
        }

        public ICommand AddFirstCommand { get; }
        public ICommand ClearSearchCommand { get; }
        public ICommand NewListCommand { get; }
        public ICommand DeleteListCommand { get; }
        public ICommand ImportCommand { get; }
        public ICommand ImportShipCommand { get; }
        public ICommand OpenShipyardCommand { get; }
        public ICommand CurrentShipCommand { get; }

        #region Search
        private string searchText = string.Empty;
        public string SearchText
        {
            get => searchText;
            set
            {
                if (!SetProperty(ref searchText, value ?? string.Empty))
                    return;

                SearchResults = [.. EngineeringSearch.Search(searchText).Select(x => new SearchResultVM(x, Add))];
                BrokerResults = [.. TechBrokers.Search(searchText).Select(x => new BrokerResultVM(x, GetUnlock(x).IsUnlocked, y => AddBroker(y)))];
                OnPropertyChanged(nameof(SearchResults));
                OnPropertyChanged(nameof(BrokerResults));
                OnPropertyChanged(nameof(IsSearching));
                OnPropertyChanged(nameof(NothingFound));
            }
        }

        public IReadOnlyList<SearchResultVM> SearchResults { get; private set; } = [];
        public bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);
        /// <summary>From technology brokers.</summary>
        public IReadOnlyList<BrokerResultVM> BrokerResults { get; private set; } = [];
        public bool NothingFound => IsSearching && SearchResults.Count == 0 && BrokerResults.Count == 0;

        private void AddFirst()
        {
            var first = SearchResults.Count > 0 ? SearchResults[0].AddCommand : BrokerResults.Count > 0 ? BrokerResults[0].AddCommand : null;

            if (first == null)
                return;

            first.Execute(null);
            SearchText = string.Empty;
        }

        private void Add(EngineeringSearchResult result, int grade)
        {
            var blueprint = result.Option.Blueprint?.FDEVName ?? string.Empty;
            var same = Items.FirstOrDefault(x => x.Item.Module == result.Option.Module
                                                 && x.Item.Item == null
                                                 && x.Item.Blueprint == blueprint
                                                 && x.Item.Grade == grade
                                                 && x.Item.Effect == result.Effect?.FDEVName);

            //Adding the same thing again is for another module, such as a second multi-cannon
            if (same != null)
            {
                same.Count++;
                return;
            }

            var item = new EngineeringWishlistItem { Module = result.Option.Module, Blueprint = blueprint, Grade = grade, Effect = result.Effect?.FDEVName };
            SelectedList.Items.Insert(0, item);
            Items.Insert(0, CreateItem(item));
            OnItemsChanged();
        }
        #endregion

        #region Technology brokers
        /// <summary>What the list has from technology brokers.</summary>
        public ObservableCollection<BrokerWishlistItemVM> BrokerItems { get; } = [];
        //What the modules on the commander's ships show is unlocked. Those in storage are in the store
        private HashSet<string> shipUnlocks = [];

        private BrokerUnlock GetUnlock(BrokerItem item)
        {
            var unlock = engineeringStore.GetUnlock(item);
            return unlock.Proof < BrokerProof.Owned && shipUnlocks.Contains(item.Id) ? new(BrokerProof.Owned) : unlock;
        }

        private CommodityStock GetCommodity(string name)
        {
            var carried = sharedData.CurrentShipCargo?.Where(x => x.FDevName.Equals(name, StringComparison.OrdinalIgnoreCase)).Sum(x => x.Count) ?? 0;
            var stored = carrierStore.PersonalCarrierData?.Stock.Where(x => !x.Stolen && x.FdevName.Equals($"${name}_name;", StringComparison.OrdinalIgnoreCase)).Sum(x => x.StockCount) ?? 0;
            return new(carried, (int)stored);
        }

        //An unlock is done once, and a purchase for every one bought since it was added
        private List<BrokerNeed> GetBrokerNeeds(EngineeringWishlist list) =>
            [.. list.BrokerItems.Select(x => (Saved: x, Item: TechBrokers.Find(x.Id)!))
                                .Select(x => new BrokerNeed(x.Item, x.Item.IsPurchase
                                    ? Math.Max(0, x.Saved.Count - engineeringStore.GetDeals(x.Item).Count(y => y.Time > x.Saved.Added))
                                    : GetUnlock(x.Item).IsUnlocked ? 0 : 1))];

        /// <returns>The name of the list.</returns>
        private string AddBroker(BrokerItem item)
        {
            if (BrokerItems.FirstOrDefault(x => x.Broker == item) is { } same)
            {
                //Nobody needs to unlock the same thing twice
                if (item.IsPurchase)
                    same.Count++;

                return SelectedList.Name;
            }

            var added = new BrokerWishlistItem { Id = item.Id, Added = DateTime.UtcNow };
            SelectedList.BrokerItems.Insert(0, added);
            BrokerItems.Insert(0, CreateBrokerItem(added));
            OnItemsChanged();
            return SelectedList.Name;
        }

        private BrokerWishlistItemVM CreateBrokerItem(BrokerWishlistItem item) =>
            new(item, TechBrokers.Find(item.Id)!, OnItemsChanged, RemoveBrokerItem, ShowBroker);

        private void RemoveBrokerItem(BrokerWishlistItemVM item)
        {
            SelectedList.BrokerItems.Remove(item.Item);
            BrokerItems.Remove(item);
            OnItemsChanged();
        }

        private void ShowBroker(BrokerItem item)
        {
            Brokers.Select(item);
            SelectedTab = TechBrokersTab;
        }

        private void ShowSites(BrokerItem item)
        {
            Sites.Show(GuardianSitesVM.GetFilter(item));
            SelectedTab = GuardianSitesTab;
        }
        #endregion

        #region Wishlists
        private EngineeringWishlist SelectedList => wishlists.Lists[wishlists.Selected];

        public IReadOnlyList<WishlistChoice> Lists { get; private set; } = [];

        public WishlistChoice? SelectedChoice
        {
            get => isReplacingChoices ? null : Lists.ElementAtOrDefault(wishlists.Selected);
            set
            {
                //The combo box sends null while its lists change
                if (value == null || value.Index >= wishlists.Lists.Count || value.Index == wishlists.Selected)
                    return;

                wishlists.Selected = value.Index;
                Save();
                OnListChanged();
            }
        }

        public string ListName
        {
            get => SelectedList.Name;
            set
            {
                var name = value?.Trim();

                if (!string.IsNullOrEmpty(name) && name != SelectedList.Name)
                {
                    SelectedList.Name = name;
                    OnItemsChanged();
                }

                OnNamesChanged();
            }
        }

        public ObservableCollection<WishlistItemVM> Items { get; } = [];
        public bool HasItems => Items.Count > 0 || BrokerItems.Count > 0;

        public bool HideDone
        {
            get => settingsStore.EngineeringViewSettings.HideDoneModules;
            set
            {
                settingsStore.EngineeringViewSettings.HideDoneModules = value;
                OnPropertyChanged();
                UpdateShown();
            }
        }

        /// <summary>Such as "2 hidden". Null if none are.</summary>
        public string? HiddenItems { get; private set; }

        private void UpdateShown()
        {
            foreach (var item in Items)
                item.IsShown = !HideDone || !item.IsDone || item.IsUnchanged;

            foreach (var item in BrokerItems)
                item.IsShown = !HideDone || !item.IsDone;

            var hidden = Items.Count(x => !x.IsShown) + BrokerItems.Count(x => !x.IsShown);
            HiddenItems = hidden == 0 ? null : Loc.Format($"{hidden} hidden");
            OnPropertyChanged(nameof(HiddenItems));
        }

        private void NewList()
        {
            AddList(new() { Name = GetUnusedName("Wishlist") });
        }

        private void AddList(EngineeringWishlist list)
        {
            wishlists.Lists.Add(list);
            wishlists.Selected = wishlists.Lists.Count - 1;
            Save();
            OnListChanged();
        }

        private void AddFromEditor(EngineeringWishlist list)
        {
            list.Name = GetUnusedName(list.Name);
            AddList(list);
            SelectedTab = 0;
        }

        private string AddFromLookup(EngineeringSearchResult result, int grade)
        {
            Add(result, grade);
            return SelectedList.Name;
        }

        private string GetUnusedName(string name)
        {
            var unused = name;

            for (var i = 2; wishlists.Lists.Any(x => x.Name == unused); i++)
                unused = $"{name} {i}";

            return unused;
        }

        private void AskDeleteList()
        {
            if (HasItems && ODDialogService.ShowWithOwner(Application.Current.MainWindow, Loc.Get("Delete Wishlist?"), Loc.Format($"Delete {SelectedList.Name}?"), MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;

            DeleteList();
        }

        private void DeleteList()
        {
            wishlists.Lists.RemoveAt(wishlists.Selected);

            if (wishlists.Lists.Count == 0)
                wishlists.Lists.Add(new() { Name = "Wishlist" });

            wishlists.Selected = Math.Min(wishlists.Selected, wishlists.Lists.Count - 1);
            Save();
            OnListChanged();
        }

        private void LoadWishlists()
        {
            commanderId = settingsStore.SelectedCommanderID;
            wishlists = wishlistStore.Load(commanderId.Value);
            ShipEditor.Load(commanderId.Value);
            OnListChanged();
        }

        private void Save()
        {
            if (commanderId is { } id)
                wishlistStore.Save(id, wishlists);
        }

        private void OnListChanged()
        {
            Items.Clear();

            foreach (var item in SelectedList.Items)
                Items.Add(CreateItem(item));

            BrokerItems.Clear();

            foreach (var item in SelectedList.BrokerItems)
                BrokerItems.Add(CreateBrokerItem(item));

            OnNamesChanged();
            OnPropertyChanged(nameof(SelectedShip));
            UpdateMaterials();
            MoveDoneToEnd();
        }

        //Only when a list is opened, so that rows don't move while crafting
        private void MoveDoneToEnd()
        {
            foreach (var item in Items.Where(x => x.IsDone).ToList())
                Items.Move(Items.IndexOf(item), Items.Count - 1);
        }

        private void OnNamesChanged()
        {
            ReplaceChoices(nameof(Lists), nameof(SelectedChoice), () => Lists = [.. wishlists.Lists.Select((x, i) => new WishlistChoice(i, x.Name))]);
            OnPropertyChanged(nameof(ListName));
        }

        private bool isReplacingChoices;

        //A combo box shows nothing if its selection isn't cleared before its choices are replaced
        private void ReplaceChoices(string choices, string selected, Action replace)
        {
            isReplacingChoices = true;
            OnPropertyChanged(selected);
            replace();
            OnPropertyChanged(choices);
            isReplacingChoices = false;
            OnPropertyChanged(selected);
        }

        private WishlistItemVM CreateItem(EngineeringWishlistItem item) => new(item, OnItemsChanged, RemoveItem);

        private void RemoveItem(WishlistItemVM item)
        {
            SelectedList.Items.Remove(item.Item);
            Items.Remove(item);
            OnItemsChanged();
        }

        private void OnItemsChanged()
        {
            Save();
            UpdateMaterials();
        }
        #endregion

        #region Ships
        private static WishlistShip NoShip => new(null, Loc.Get("No ship"));

        /// <summary>Ships the list can be compared with.</summary>
        public IReadOnlyList<WishlistShip> Ships { get; private set; } = [NoShip];

        public WishlistShip? SelectedShip
        {
            get => isReplacingChoices ? null : Ships.FirstOrDefault(x => x.Id == SelectedList.ShipId) ?? Ships[0];
            set
            {
                //The combo box sends null while its ships change
                if (value == null || value.Id == SelectedList.ShipId)
                    return;

                SelectedList.ShipId = value.Id;
                OnPropertyChanged();
                OnItemsChanged();
            }
        }

        private void SelectCurrentShip()
        {
            if (sharedData.CurrentShipInfo is { } ship)
                SelectedShip = Ships.FirstOrDefault(x => x.Id == ship.ShipId);
        }

        public ShipyardWebSite OpenShipyardSite => settingsStore.StatusBarSettings.ShipyardPreference;
        public string OpenShipyardText => Loc.Format($"Open on {OpenShipyardSite}");

        private ShipInfo? FindShip() => FindShip(SelectedList);
        private ShipInfo? FindShip(EngineeringWishlist list) => list.ShipId is { } id ? sharedData.Ships.FirstOrDefault(x => x.ShipId == id) : null;

        private void UpdateShips()
        {
            var ships = sharedData.Ships.Select(x => new WishlistShip(x.ShipId, x.Name == x.ShipType ? $"{x.Name} {x.Ident}".Trim() : $"{x.Name} ({x.ShipType})"))
                                        .OrderBy(x => x.Name, StringComparer.CurrentCulture)
                                        .Prepend(NoShip)
                                        .ToList();

            ShipEditor.UpdateOwnShips(ships);

            if (ships.SequenceEqual(Ships))
                return;

            ReplaceChoices(nameof(Ships), nameof(SelectedShip), () => Ships = ships);
        }

        private async void ImportFromClipboard()
        {
            string? text = null;

            try
            {
                text = Clipboard.GetText();
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                //Another program has the clipboard open
            }

            var (full, error) = await shortLinks.ExpandAsync(text);
            ShowImportMessage(error ?? Import(full));
        }

        private static void ShowImportMessage(string? message)
        {
            if (message != null)
                ODDialogService.ShowWithOwner(Application.Current.MainWindow, Loc.Get("Import"), message);
        }

        /// <summary>Also adds the modules without any engineering, to choose some for.</summary>
        public bool ImportUnmodified
        {
            get => settingsStore.EngineeringViewSettings.ImportUnmodified;
            set
            {
                settingsStore.EngineeringViewSettings.ImportUnmodified = value;
                OnPropertyChanged();
            }
        }

        /// <summary>Adds a list of what the current ship has, to be changed.</summary>
        /// <returns>Anything to tell the user, or null.</returns>
        internal string? ImportShip()
        {
            if (commanderId == null || sharedData.CurrentShipInfo is not { } ship)
                return Loc.Get("Wait for your journals to load, then try again.");

            var build = ShipBuild.Read(ship, ImportUnmodified);
            var leftOut = GetLeftOut(build, Loc.Get("Left out, as they can't be changed or there is no recipe for them:"));

            if (build.Items.Count == 0)
                return leftOut ?? Loc.Get("Your ship has no engineering yet. Tick the box to include unmodified modules, then try again.");

            AddList(new() { Name = GetUnusedName(ship.Name), Items = [.. build.Items], ShipId = ship.ShipId });
            return leftOut;
        }

        private static string? GetLeftOut(ShipBuild build, string reason) => build.Skipped.Count == 0 ? null
            : $"{reason}\n{string.Join("\n", build.Skipped.GroupBy(x => x).Select(x => x.Count() > 1 ? $"{x.Key} x{x.Count()}" : x.Key))}";

        /// <summary>Adds a list for a build.</summary>
        /// <returns>Anything to tell the user, or null.</returns>
        internal string? Import(string? text)
        {
            if (commanderId == null)
                return Loc.Get("Wait for your journals to load, then try again.");

            if (ShipBuild.Read(text, out var error, ImportUnmodified) is not { } build)
                return error;

            var leftOut = GetLeftOut(build, Loc.Get("Left out, as there is no recipe for them:"));

            if (build.Items.Count == 0)
                return leftOut ?? Loc.Get("That build has no engineering to add.");

            var ship = FindShip(build);
            var name = build.Name.Length > 0 ? build.Name : ship?.Name ?? EliteHelpers.ConvertShipName(build.Ship);
            AddList(new() { Name = GetUnusedName(name), Items = [.. build.Items], ShipId = ship?.ShipId });

            return leftOut;
        }

        //Builds don't have the ship's ID, and Coriolis leaves out its name as well
        private ShipInfo? FindShip(ShipBuild build)
        {
            var ships = sharedData.Ships.Where(x => string.Equals(x.ShipTypeFDEVName, build.Ship, StringComparison.OrdinalIgnoreCase)).ToList();

            return ships.Find(x => build.Ident.Length > 0 && IsSame(x.Ident, build.Ident) && (build.Name.Length == 0 || IsSame(x.Name, build.Name)))
                ?? ships.Find(x => build.Name.Length > 0 && IsSame(x.Name, build.Name))
                ?? ships.Find(x => x == sharedData.CurrentShipInfo)
                ?? ships.FirstOrDefault();

            static bool IsSame(string? first, string second) => string.Equals(first?.Trim(), second, StringComparison.OrdinalIgnoreCase);
        }

        private void OnShipChanged(object? sender, ShipInfo? ship)
        {
            if (IsLive)
                RunOnUi(UpdateMaterials);
        }

        private void OnSharedDataLive(object? sender, bool live)
        {
            if (!live || !IsLive)
                return;

            RunOnUi(() =>
            {
                UpdateMaterials();
                UpdateEngineers();
                MoveDoneToEnd();
            });
        }
        #endregion

        #region Materials
        private IReadOnlyList<WishlistMaterialVM> allMaterials = [];
        public IReadOnlyList<WishlistMaterialVM> Materials => HideReadyMaterials ? [.. allMaterials.Where(x => x.State != WishlistMaterialState.Ready)] : allMaterials;

        public bool HideReadyMaterials
        {
            get => settingsStore.EngineeringViewSettings.HideReadyMaterials;
            set
            {
                settingsStore.EngineeringViewSettings.HideReadyMaterials = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Materials));
            }
        }

        /// <summary>Only things from technology brokers take these.</summary>
        public IReadOnlyList<WishlistCommodityVM> Commodities { get; private set; } = [];
        public bool HasCommodities => Commodities.Count > 0;

        public string Summary { get; private set; } = string.Empty;
        /// <summary>Null if the list doesn't need any.</summary>
        public string? MercCoins { get; private set; }
        public bool IsShortOfMercCoins { get; private set; }

        private void UpdateMaterials()
        {
            UpdateShips();
            var ship = FindShip();
            var progress = WishlistMatcher.Match(SelectedList, ship?.Modules);
            shipUnlocks = [.. sharedData.Ships.SelectMany(x => x.Modules).Select(x => TechBrokers.FindUnlock(x.Item, x.Engineering?.BlueprintName)?.Id).OfType<string>()];
            var brokers = GetBrokerNeeds(SelectedList);
            var requirements = WishlistRequirements.Create(SelectedList, engineeringStore.GetMaterialCount, engineeringStore.GetEngineer, progress, brokers);
            var (manufactured, encoded, raw) = sharedData.GetNearestTraders();
            var position = sharedData.CurrentSystem?.Position;

            var traders = new Dictionary<MaterialType, IReadOnlyList<string>>
            {
                { MaterialType.Manufactured, GetTraders(manufactured, position) },
                { MaterialType.Encoded, GetTraders(encoded, position) },
                { MaterialType.Raw, GetTraders(raw, position) },
            };

            allMaterials = [.. requirements.Materials.Select(x => new WishlistMaterialVM(x, traders.GetValueOrDefault(x.Material.Type, [])))];
            Commodities = [.. requirements.Commodities.Select(x => new WishlistCommodityVM(x, EliteCommodityHelpers.GetCommodityFromPartial(x.FDEVName, x.FDEVName).EnglishName, GetCommodity(x.FDEVName)))
                                                      .OrderBy(x => x.IsReady).ThenBy(x => x.Name, StringComparer.CurrentCulture)];
            Summary = GetSummary(allMaterials);

            var coins = engineeringStore.MercCoins;
            IsShortOfMercCoins = requirements.MercCoins > coins;
            MercCoins = requirements.MercCoins == 0 ? null
                : coins == null ? Loc.Format($"{requirements.MercCoins:N0} merc coins needed")
                : Loc.Format($"{requirements.MercCoins:N0} merc coins needed, you have {coins:N0}");

            foreach (var item in Items)
                item.UpdateStatus(engineeringStore.GetMaterialCount, engineeringStore.GetEngineer, progress[item.Item], ship != null);

            foreach (var (item, need) in BrokerItems.Zip(brokers))
                item.UpdateStatus(need.Left, engineeringStore.GetMaterialCount, GetCommodity);

            UpdateShown();
            UpdateRoute(progress, ship);
            Lookup.Update();

            ShipMaterials.UpdateTraders(raw, manufactured, encoded, position);
            var needed = wishlists.Lists.Select(x => (x.Name, Needed: WishlistRequirements.GetNeeded(x, engineeringStore.GetEngineer, WishlistMatcher.Match(x, FindShip(x)?.Modules), GetBrokerNeeds(x)))).ToList();
            ShipMaterials.UpdateMaterials(engineeringStore.GetMaterialCount, MaterialNeed.Combine(needed));

            Brokers.Update(GetUnlock, engineeringStore.GetDeals, engineeringStore.GetMaterialCount, GetCommodity, position, sharedData.CurrentSystem?.Name);
            Sites.Update(needed.SelectMany(x => x.Needed).GroupBy(x => x.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Key, x => x.Sum(y => y.Value), StringComparer.OrdinalIgnoreCase),
                         engineeringStore.GetMaterialCount, position);

            OnPropertyChanged(nameof(Materials));
            OnPropertyChanged(nameof(Commodities));
            OnPropertyChanged(nameof(HasCommodities));
            OnPropertyChanged(nameof(Summary));
            OnPropertyChanged(nameof(MercCoins));
            OnPropertyChanged(nameof(IsShortOfMercCoins));
            OnPropertyChanged(nameof(HasItems));
            CommandManager.InvalidateRequerySuggested();
        }

        private static string GetSummary(IReadOnlyList<WishlistMaterialVM> materials)
        {
            if (materials.Count == 0)
                return Loc.Get("Nothing needed yet");

            var find = materials.Count(x => x.State == WishlistMaterialState.Short);
            var trade = materials.Count(x => x.State == WishlistMaterialState.Trade);

            if (find == 0 && trade == 0)
                return Loc.Get("You have everything");

            var parts = new List<string>();

            if (find > 0)
                parts.Add(Loc.Format($"{find} to find"));
            if (trade > 0)
                parts.Add(Loc.Format($"{trade} to trade for"));

            parts.Add(Loc.Format($"{materials.Count - find - trade} ready"));
            return string.Join(", ", parts);
        }

        private static List<string> GetTraders(IEnumerable<MaterialTrader> traders, Position? position) =>
            position == null ? [] : [.. traders.Take(2).Select(x => $"{x.SystemName} / {x.StationName}, {position.DistanceFrom(x.Position):N1} ly")];
        #endregion

        #region Route
        /// <summary>Engineers to visit for everything that isn't done, in order.</summary>
        public IReadOnlyList<WishlistStopVM> Stops { get; private set; } = [];
        /// <summary>What none of the unlocked engineers can do, and who could.</summary>
        public IReadOnlyList<string> Unavailable { get; private set; } = [];
        public bool HasRoute => Stops.Count > 0 || Unavailable.Count > 0;
        public string RouteSummary { get; private set; } = string.Empty;
        public string RouteDetails { get; private set; } = string.Empty;

        private void UpdateRoute(IReadOnlyDictionary<EngineeringWishlistItem, IReadOnlyList<ModuleProgress>> progress, ShipInfo? wishlistShip)
        {
            Stops = [];
            Unavailable = [];
            RouteSummary = string.Empty;

            //Nowhere to start from until the first system is known
            if (sharedData.CurrentSystem?.Position is { } start)
            {
                var ship = wishlistShip ?? sharedData.CurrentShipInfo;
                var route = WishlistRoute.Plan(progress, engineeringStore.GetEngineer, start, ship, wishlistShip != null);
                var hasRange = ship?.JumpRangeFullTank > 0;

                Stops = [.. route.Stops.Select((x, i) => WishlistStopVM.Create(i + 1, i == 0, x, [.. x.Items.Select(WishlistItemVM.GetDescription)], hasRange, notification.SetClipboard))];
                Unavailable = [.. route.Unavailable.Select(x => Loc.Format($"{WishlistItemVM.GetDescription(x)}: unlock {string.Join(Loc.Get(" or "), EngineeringRecipes.EngineersFor(x.Item.Module, x.NeedsGrades ? x.Item.Grade : 1).Select(y => y.Name))}"))];

                if (Stops.Count > 0)
                    RouteSummary = Loc.Count(Stops.Count, $"{Stops.Count} stop", $"{Stops.Count} stops") + $", {WishlistStopVM.GetTravel(route.TotalDistance, hasRange ? route.TotalJumps : null)}";

                RouteDetails = hasRange ? Loc.Format($"Jumps are for {ship!.Name} with a full tank and no cargo") : Loc.Get("Jumps aren't shown as the ship's jump range isn't known");
            }

            OnPropertyChanged(nameof(Stops));
            OnPropertyChanged(nameof(Unavailable));
            OnPropertyChanged(nameof(HasRoute));
            OnPropertyChanged(nameof(RouteSummary));
            OnPropertyChanged(nameof(RouteDetails));
        }
        #endregion

        #region Engineers
        /// <summary>Every ship engineer, unlocked or not.</summary>
        private readonly IReadOnlyList<EngineerVM> engineers;
        public EngineerListVM Engineers { get; }

        private void UpdateEngineers()
        {
            var unlocked = engineers.Count(x => engineeringStore.GetEngineer(x.Name)?.IsUnlocked == true);
            Engineers.Update(engineeringStore.GetEngineer, sharedData.CurrentSystem?.Position, Loc.Format($"{unlocked} of {engineers.Count} ship engineers unlocked"), HasPermit);
        }

        //The journal doesn't list permits, but nobody gets to the system without one
        private bool? HasPermit(EngineerVM engineer) =>
            sharedData.VisitTimestamps.ContainsKey((ulong)engineer.Engineer.System.Address) ? true : engineeringStore.HasRankFor(engineer.Permit);
        #endregion

        private void OnStoreLive(object? sender, bool live)
        {
            if (!live)
                return;

            RunOnUi(() =>
            {
                OnModelLive(true);
                LoadWishlists();
                UpdateEngineers();
            });
        }

        private void OnMaterialsUpdated(object? sender, EventArgs e) => RunOnUi(UpdateMaterials);

        private void OnCarrierUpdated(object? sender, FleetCarrier carrier)
        {
            if (IsLive)
                RunOnUi(UpdateMaterials);
        }

        private void OnLockerUpdated(object? sender, EventArgs e) => RunOnUi(Lookup.Update);

        private void OnEngineersUpdated(object? sender, EventArgs e) => RunOnUi(() =>
        {
            UpdateMaterials();
            UpdateEngineers();
        });

        private void OnCurrentSystemChanged(object? sender, StarSystem? system)
        {
            if (system != null && IsLive)
                OnEngineersUpdated(sender, EventArgs.Empty);
        }

        //Journal events come from other threads, and the lists belong to the view
        private void RunOnUi(Action action)
        {
            Application.Current?.Dispatcher.InvokeAsync(() =>
            {
                if (!disposed)
                    action();
            });
        }

        public override void Dispose()
        {
            if (disposed)
                return;

            disposed = true;
            Foot.Dispose();
            engineeringStore.StoreLive -= OnStoreLive;
            engineeringStore.MaterialsUpdated -= OnMaterialsUpdated;
            engineeringStore.MercCoinsUpdated -= OnMaterialsUpdated;
            engineeringStore.EngineersUpdated -= OnEngineersUpdated;
            engineeringStore.BrokersUpdated -= OnMaterialsUpdated;
            footStore.LockerUpdated -= OnLockerUpdated;
            sharedData.CurrentSystemChanged -= OnCurrentSystemChanged;
            sharedData.ShipChangedEvent -= OnShipChanged;
            sharedData.ShipCargoUpdatedEvent -= OnShipChanged;
            carrierStore.PersonalCarrierStockUpdated -= OnCarrierUpdated;
            sharedData.StoreLive -= OnSharedDataLive;
        }

        public override string ToString() => Loc.Get("Engineering Wishlist");
    }
}
