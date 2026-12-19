using ODEliteTracker.Models.Engineering;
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
        private readonly SharedDataStore sharedData;
        private readonly SettingsStore settingsStore;
        private readonly NotificationService notification;

        private EngineeringWishlists wishlists = new() { Lists = [new() { Name = "Wishlist" }] };
        //Null until a commander's lists are loaded, so that the empty one above is never saved over them
        private int? commanderId;
        private bool disposed;

        public EngineeringViewModel(EngineeringDataStore engineeringStore,
                                    EngineeringWishlistStore wishlistStore,
                                    SharedDataStore sharedData,
                                    SettingsStore settingsStore,
                                    NotificationService notification)
        {
            this.engineeringStore = engineeringStore;
            this.wishlistStore = wishlistStore;
            this.sharedData = sharedData;
            this.settingsStore = settingsStore;
            this.notification = notification;

            AddFirstCommand = new ODRelayCommand(_ => AddFirst());
            ClearSearchCommand = new ODRelayCommand(_ => SearchText = string.Empty);
            NewListCommand = new ODRelayCommand(_ => NewList());
            DeleteListCommand = new ODRelayCommand(_ => AskDeleteList(), _ => wishlists.Lists.Count > 1 || HasItems);

            ImportCommand = new ODRelayCommand(_ => ImportFromClipboard());
            OpenShipyardCommand = new ODRelayCommand(_ => FindShip()?.OpenShipyard(this.settingsStore.StatusBarSettings.ShipyardPreference), _ => FindShip() != null);

            CurrentShipCommand = new ODRelayCommand(_ => SelectCurrentShip(), _ => this.sharedData.CurrentShipInfo is { } ship && ship.ShipId != SelectedList.ShipId);

            Engineers = [.. EngineeringRecipes.Engineers.OrderBy(x => x.Name, StringComparer.CurrentCulture).Select(x => new EngineerVM(x, this.notification.SetClipboard))];

            this.engineeringStore.StoreLive += OnStoreLive;
            this.engineeringStore.MaterialsUpdated += OnMaterialsUpdated;
            this.engineeringStore.MercCoinsUpdated += OnMaterialsUpdated;
            this.engineeringStore.EngineersUpdated += OnEngineersUpdated;
            this.sharedData.CurrentSystemChanged += OnCurrentSystemChanged;
            this.sharedData.ShipChangedEvent += OnShipChanged;
            this.sharedData.StoreLive += OnSharedDataLive;

            if (this.engineeringStore.IsLive)
            {
                LoadWishlists();
                UpdateEngineers();
            }
        }

        public override bool IsLive => engineeringStore.IsLive;
        public GridSize GridSize => settingsStore.EngineeringViewSettings.GridSize;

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
                OnPropertyChanged(nameof(SearchResults));
                OnPropertyChanged(nameof(IsSearching));
                OnPropertyChanged(nameof(NothingFound));
            }
        }

        public IReadOnlyList<SearchResultVM> SearchResults { get; private set; } = [];
        public bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);
        public bool NothingFound => IsSearching && SearchResults.Count == 0;

        private void AddFirst()
        {
            if (SearchResults.Count == 0)
                return;

            SearchResults[0].AddCommand.Execute(null);
            SearchText = string.Empty;
        }

        private void Add(EngineeringSearchResult result, int grade)
        {
            var blueprint = result.Option.Blueprint.FDEVName;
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
                    Save();
                }

                OnNamesChanged();
            }
        }

        public ObservableCollection<WishlistItemVM> Items { get; } = [];
        public bool HasItems => Items.Count > 0;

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

        private string GetUnusedName(string name)
        {
            var unused = name;

            for (var i = 2; wishlists.Lists.Any(x => x.Name == unused); i++)
                unused = $"{name} {i}";

            return unused;
        }

        private void AskDeleteList()
        {
            if (HasItems && ODDialogService.ShowWithOwner(Application.Current.MainWindow, "Delete Wishlist?", $"Delete {SelectedList.Name}?", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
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
        private static readonly WishlistShip noShip = new(null, "No ship");

        /// <summary>Ships the list can be compared with.</summary>
        public IReadOnlyList<WishlistShip> Ships { get; private set; } = [noShip];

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

        public string OpenShipyardText => $"Open on {settingsStore.StatusBarSettings.ShipyardPreference}";

        private ShipInfo? FindShip() => SelectedList.ShipId is { } id ? sharedData.Ships.FirstOrDefault(x => x.ShipId == id) : null;

        private void UpdateShips()
        {
            var ships = sharedData.Ships.Select(x => new WishlistShip(x.ShipId, x.Name == x.ShipType ? $"{x.Name} {x.Ident}".Trim() : $"{x.Name} ({x.ShipType})"))
                                        .OrderBy(x => x.Name, StringComparer.CurrentCulture)
                                        .Prepend(noShip)
                                        .ToList();

            if (ships.SequenceEqual(Ships))
                return;

            ReplaceChoices(nameof(Ships), nameof(SelectedShip), () => Ships = ships);
        }

        private void ImportFromClipboard()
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

            if (Import(text) is { } message)
                ODDialogService.ShowWithOwner(Application.Current.MainWindow, "Import Build", message);
        }

        /// <summary>Adds a list for a build.</summary>
        /// <returns>Anything to tell the user, or null.</returns>
        internal string? Import(string? text)
        {
            if (commanderId == null)
                return "Wait for your journals to load, then try again.";

            if (ShipBuild.Read(text, out var error) is not { } build)
                return error;

            if (build.Items.Count == 0)
                return "That build has no engineering to add.";

            var ship = FindShip(build);
            var name = build.Name.Length > 0 ? build.Name : ship?.Name ?? EliteHelpers.ConvertShipName(build.Ship);
            AddList(new() { Name = GetUnusedName(name), Items = [.. build.Items], ShipId = ship?.ShipId });

            return build.Skipped.Count == 0 ? null
                : $"Left out, as engineers can't make them:\n{string.Join("\n", build.Skipped.GroupBy(x => x).Select(x => x.Count() > 1 ? $"{x.Key} x{x.Count()}" : x.Key))}";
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
        public IReadOnlyList<WishlistMaterialVM> Materials { get; private set; } = [];
        public string Summary { get; private set; } = string.Empty;
        /// <summary>Null if the list doesn't need any.</summary>
        public string? MercCoins { get; private set; }
        public bool IsShortOfMercCoins { get; private set; }

        private void UpdateMaterials()
        {
            UpdateShips();
            var ship = FindShip();
            var progress = WishlistMatcher.Match(SelectedList, ship?.Modules);
            var requirements = WishlistRequirements.Create(SelectedList, engineeringStore.GetMaterialCount, engineeringStore.GetEngineer, progress);
            var (manufactured, encoded, raw) = sharedData.GetNearestTraders();
            var position = sharedData.CurrentSystem?.Position;

            var traders = new Dictionary<MaterialType, IReadOnlyList<string>>
            {
                { MaterialType.Manufactured, GetTraders(manufactured, position) },
                { MaterialType.Encoded, GetTraders(encoded, position) },
                { MaterialType.Raw, GetTraders(raw, position) },
            };

            Materials = [.. requirements.Materials.Select(x => new WishlistMaterialVM(x, traders.GetValueOrDefault(x.Material.Type, [])))];
            Summary = GetSummary(Materials);

            var coins = engineeringStore.MercCoins;
            IsShortOfMercCoins = requirements.MercCoins > coins;
            MercCoins = requirements.MercCoins == 0 ? null
                : coins == null ? $"{requirements.MercCoins:N0} merc coins needed"
                : $"{requirements.MercCoins:N0} merc coins needed, you have {coins:N0}";

            foreach (var item in Items)
                item.UpdateStatus(engineeringStore.GetMaterialCount, engineeringStore.GetEngineer, progress[item.Item], ship != null);

            UpdateRoute(progress, ship);

            OnPropertyChanged(nameof(Materials));
            OnPropertyChanged(nameof(Summary));
            OnPropertyChanged(nameof(MercCoins));
            OnPropertyChanged(nameof(IsShortOfMercCoins));
            OnPropertyChanged(nameof(HasItems));
            CommandManager.InvalidateRequerySuggested();
        }

        private static string GetSummary(IReadOnlyList<WishlistMaterialVM> materials)
        {
            if (materials.Count == 0)
                return "Nothing needed yet";

            var find = materials.Count(x => x.State == WishlistMaterialState.Short);
            var trade = materials.Count(x => x.State == WishlistMaterialState.Trade);

            if (find == 0 && trade == 0)
                return "You have everything";

            var parts = new List<string>();

            if (find > 0)
                parts.Add($"{find} to find");
            if (trade > 0)
                parts.Add($"{trade} to trade for");

            parts.Add($"{materials.Count - find - trade} ready");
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

                Stops = [.. route.Stops.Select((x, i) => new WishlistStopVM(i + 1, x, hasRange, notification.SetClipboard))];
                Unavailable = [.. route.Unavailable.Select(x => $"{WishlistItemVM.GetDescription(x)}: unlock {string.Join(" or ", EngineeringRecipes.EngineersFor(x.Item.Module, x.NeedsGrades ? x.Item.Grade : 1).Select(y => y.Name))}")];

                if (Stops.Count > 0)
                    RouteSummary = $"{Stops.Count} {(Stops.Count == 1 ? "stop" : "stops")}, {WishlistStopVM.GetTravel(route.TotalDistance, hasRange ? route.TotalJumps : null)}";

                RouteDetails = hasRange ? $"Jumps are for {ship!.Name} with a full tank and no cargo" : "Jumps aren't shown as the ship's jump range isn't known";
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
        public IReadOnlyList<EngineerVM> Engineers { get; }
        public string EngineerSummary { get; private set; } = string.Empty;

        private void UpdateEngineers()
        {
            var position = sharedData.CurrentSystem?.Position;

            foreach (var engineer in Engineers)
                engineer.Update(engineeringStore.GetEngineer(engineer.Name), position);

            EngineerSummary = $"{Engineers.Count(x => x.IsUnlocked)} of {Engineers.Count} ship engineers unlocked";
            OnPropertyChanged(nameof(EngineerSummary));
        }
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
            engineeringStore.StoreLive -= OnStoreLive;
            engineeringStore.MaterialsUpdated -= OnMaterialsUpdated;
            engineeringStore.MercCoinsUpdated -= OnMaterialsUpdated;
            engineeringStore.EngineersUpdated -= OnEngineersUpdated;
            sharedData.CurrentSystemChanged -= OnCurrentSystemChanged;
            sharedData.ShipChangedEvent -= OnShipChanged;
            sharedData.StoreLive -= OnSharedDataLive;
        }

        public override string ToString() => "Engineering Wishlist";
    }
}
