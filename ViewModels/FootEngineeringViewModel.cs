using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODEliteTracker.Models.FleetCarrier;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Engineering;
using ODMVVM.Commands;
using ODMVVM.Helpers.Engineering;
using ODMVVM.Services.MessageBox;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels
{
    /// <param name="Id">Null for not comparing, or <see cref="FootWishlist.AllGear"/>.</param>
    public sealed record FootCompareChoice(long? Id, string Name);

    /// <summary>The on foot tabs of the engineering view.</summary>
    public sealed class FootEngineeringViewModel : ODObservableObject, IDisposable
    {
        //For when the ship's drive isn't known, so that the stops still come out in a sensible order
        private const double UnknownJumpRange = 30;

        private readonly FootEngineeringDataStore footStore;
        private readonly EngineeringDataStore engineeringStore;
        private readonly EngineeringWishlistStore wishlistStore;
        private readonly FleetCarrierDataStore carrierStore;
        private readonly SharedDataStore sharedData;
        private readonly SettingsStore settingsStore;
        private readonly NotificationService notification;

        private FootWishlists wishlists = new() { Lists = [new() { Name = "Wishlist" }] };
        //Null until a commander's lists are loaded, so that the empty one above is never saved over them
        private int? commanderId;
        private bool isReplacingChoices;
        private bool disposed;

        public FootEngineeringViewModel(FootEngineeringDataStore footStore,
                                        EngineeringDataStore engineeringStore,
                                        EngineeringWishlistStore wishlistStore,
                                        FleetCarrierDataStore carrierStore,
                                        SharedDataStore sharedData,
                                        SettingsStore settingsStore,
                                        NotificationService notification)
        {
            this.footStore = footStore;
            this.engineeringStore = engineeringStore;
            this.wishlistStore = wishlistStore;
            this.carrierStore = carrierStore;
            this.sharedData = sharedData;
            this.settingsStore = settingsStore;
            this.notification = notification;

            AddFirstCommand = new ODRelayCommand(_ => AddFirst());
            ClearSearchCommand = new ODRelayCommand(_ => SearchText = string.Empty);
            NewListCommand = new ODRelayCommand(_ => NewList());
            DeleteListCommand = new ODRelayCommand(_ => AskDeleteList(), _ => wishlists.Lists.Count > 1 || HasItems);
            CurrentLoadoutCommand = new ODRelayCommand(_ => SelectedCompare = Compares.FirstOrDefault(x => x.Id == this.footStore.CurrentLoadoutId),
                                                       _ => this.footStore.CurrentLoadoutId is { } id && id != SelectedList.CompareWith);

            AllMaterials = new(settingsStore, x => allSteps.Any(step => Mentions(step, x)));

            Engineers = [.. FootEngineering.Engineers.OrderBy(x => x.Name, StringComparer.CurrentCulture).Select(x => new EngineerVM(x, this.notification.SetClipboard))];

            this.footStore.StoreLive += OnStoreLive;
            this.footStore.LockerUpdated += OnDataUpdated;
            this.footStore.GearUpdated += OnDataUpdated;
            this.engineeringStore.StoreLive += OnOtherStoreLive;
            this.engineeringStore.EngineersUpdated += OnEngineersUpdated;
            this.carrierStore.PersonalCarrierStockUpdated += OnCarrierUpdated;
            this.carrierStore.SquadCarrierStockUpdated += OnCarrierUpdated;
            this.sharedData.CurrentSystemChanged += OnCurrentSystemChanged;
            this.sharedData.StoreLive += OnOtherStoreLive;

            if (this.footStore.IsLive)
            {
                LoadWishlists();
                UpdateEngineers();
            }
        }

        /// <summary>Shared with the ship wishlist.</summary>
        public GridSize GridSize => settingsStore.EngineeringViewSettings.GridSize;

        public ICommand AddFirstCommand { get; }
        public ICommand ClearSearchCommand { get; }
        public ICommand NewListCommand { get; }
        public ICommand DeleteListCommand { get; }
        public ICommand CurrentLoadoutCommand { get; }

        #region Search
        private string searchText = string.Empty;
        public string SearchText
        {
            get => searchText;
            set
            {
                if (!SetProperty(ref searchText, value ?? string.Empty))
                    return;

                SearchResults = [.. FootEngineering.Search(searchText).Select(x => new FootSearchResultVM(x, Add))];
                OnPropertyChanged(nameof(SearchResults));
                OnPropertyChanged(nameof(IsSearching));
                OnPropertyChanged(nameof(NothingFound));
            }
        }

        public IReadOnlyList<FootSearchResultVM> SearchResults { get; private set; } = [];
        public bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);
        public bool NothingFound => IsSearching && SearchResults.Count == 0;

        private void AddFirst()
        {
            if (SearchResults.Count == 0)
                return;

            SearchResults[0].AddCommand.Execute(null);
            SearchText = string.Empty;
        }

        private void Add(FootSearchResult result, int grade)
        {
            //Goes on one that is already in the list if there is room
            if (result.Modification is { } modification
                && Items.FirstOrDefault(x => x.Item.Gear == result.Gear.FDEVName && x.CanTake(modification)) is { } existing)
            {
                existing.AddModification(modification.FDEVName);
                return;
            }

            var item = new FootWishlistItem { Gear = result.Gear.FDEVName, Grade = Math.Clamp(grade, 2, FootEngineering.MaxGrade) };

            if (result.Modification != null)
                item.Modifications.Add(result.Modification.FDEVName);

            SelectedList.Items.Insert(0, item);
            Items.Insert(0, CreateItem(item));
            OnItemsChanged();
        }
        #endregion

        #region Wishlists
        private FootWishlist SelectedList => wishlists.Lists[wishlists.Selected];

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

        public ObservableCollection<FootWishlistItemVM> Items { get; } = [];
        public bool HasItems => Items.Count > 0;

        public bool HideDone
        {
            get => settingsStore.EngineeringViewSettings.HideDoneFootGear;
            set
            {
                settingsStore.EngineeringViewSettings.HideDoneFootGear = value;
                OnPropertyChanged();
                UpdateShown();
            }
        }

        /// <summary>Such as "2 hidden". Null if none are.</summary>
        public string? HiddenItems { get; private set; }

        private void UpdateShown()
        {
            foreach (var item in Items)
                item.IsShown = !HideDone || !item.IsDone;

            var hidden = Items.Count(x => !x.IsShown);
            HiddenItems = hidden == 0 ? null : Loc.Format($"{hidden} hidden");
            OnPropertyChanged(nameof(HiddenItems));
        }

        private void NewList()
        {
            var name = "Wishlist";

            for (var i = 2; wishlists.Lists.Any(x => x.Name == name); i++)
                name = $"Wishlist {i}";

            wishlists.Lists.Add(new() { Name = name });
            wishlists.Selected = wishlists.Lists.Count - 1;
            Save();
            OnListChanged();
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
            wishlists = wishlistStore.LoadFoot(commanderId.Value);
            OnListChanged();
        }

        private void Save()
        {
            if (commanderId is { } id)
                wishlistStore.SaveFoot(id, wishlists);
        }

        private void OnListChanged()
        {
            Items.Clear();

            foreach (var item in SelectedList.Items)
                Items.Add(CreateItem(item));

            OnNamesChanged();
            OnPropertyChanged(nameof(SelectedCompare));
            Update();

            //Only when a list is opened, so that rows don't move while crafting
            foreach (var item in Items.Where(x => x.IsDone).ToList())
                Items.Move(Items.IndexOf(item), Items.Count - 1);
        }

        private void OnNamesChanged()
        {
            ReplaceChoices(nameof(Lists), nameof(SelectedChoice), () => Lists = [.. wishlists.Lists.Select((x, i) => new WishlistChoice(i, x.Name))]);
            OnPropertyChanged(nameof(ListName));
        }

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

        private FootWishlistItemVM CreateItem(FootWishlistItem item) => new(item, OnItemsChanged, RemoveItem);

        private void RemoveItem(FootWishlistItemVM item)
        {
            SelectedList.Items.Remove(item.Item);
            Items.Remove(item);
            OnItemsChanged();
        }

        private void OnItemsChanged()
        {
            Save();
            Update();
        }
        #endregion

        #region Loadouts
        private static FootCompareChoice[] FixedCompares => [new(null, Loc.Get("Nothing")), new(FootWishlist.AllGear, Loc.Get("All my suits and weapons"))];

        /// <summary>What the list can be compared with.</summary>
        public IReadOnlyList<FootCompareChoice> Compares { get; private set; } = FixedCompares;

        public FootCompareChoice? SelectedCompare
        {
            get => isReplacingChoices ? null : Compares.FirstOrDefault(x => x.Id == SelectedList.CompareWith) ?? Compares[0];
            set
            {
                //The combo box sends null while its choices change
                if (value == null || value.Id == SelectedList.CompareWith)
                    return;

                SelectedList.CompareWith = value.Id;
                OnPropertyChanged();
                OnItemsChanged();
            }
        }

        private void UpdateCompares()
        {
            var gear = footStore.Gear.ToDictionary(x => x.Id);
            List<FootCompareChoice> compares = [.. FixedCompares,
                .. footStore.Loadouts.Select(x => new FootCompareChoice(x.Id, $"{x.Name} ({FootEngineering.GetGear(gear.GetValueOrDefault(x.SuitId)?.Gear)?.Name ?? Loc.Get("Suit")})"))
                                     .OrderBy(x => x.Name, StringComparer.CurrentCulture)];

            if (!compares.SequenceEqual(Compares))
                ReplaceChoices(nameof(Compares), nameof(SelectedCompare), () => Compares = compares);
        }

        /// <returns>Null if the list isn't being compared.</returns>
        private IEnumerable<OwnedFootGear>? GetComparedGear(FootWishlist list)
        {
            if (list.CompareWith is not { } id)
                return null;

            if (id == FootWishlist.AllGear)
                return footStore.Gear;

            return footStore.Loadouts.FirstOrDefault(x => x.Id == id) is { } loadout ? footStore.Gear.Where(x => loadout.GearIds.Contains(x.Id)) : null;
        }
        #endregion

        #region Materials
        private IReadOnlyList<FootMaterialVM> allMaterials = [];
        public IReadOnlyList<FootMaterialVM> Materials => HideReadyMaterials ? [.. allMaterials.Where(x => x.State != FootMaterialState.Ready)] : allMaterials;

        public bool HideReadyMaterials
        {
            get => settingsStore.EngineeringViewSettings.HideReadyFootMaterials;
            set
            {
                settingsStore.EngineeringViewSettings.HideReadyFootMaterials = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Materials));
            }
        }

        public string Summary { get; private set; } = string.Empty;

        private bool IsUnlocked(string engineer) => engineeringStore.GetEngineer(engineer)?.IsUnlocked == true;

        private void Update()
        {
            UpdateCompares();

            var owned = GetComparedGear(SelectedList);
            var progress = FootMatcher.Match(SelectedList, owned);
            var carrier = carrierStore.PersonalCarrierData?.FootItems;

            allMaterials = [.. FootRequirements.Create(progress.Values, footStore.GetLockerCount, x => carrier?.GetValueOrDefault(x) ?? 0)
                                            .Select(x => new FootMaterialVM(x))
                                            .OrderBy(x => x.State).ThenBy(x => x.MaterialType).ThenBy(x => x.Name, StringComparer.CurrentCulture)];
            Summary = GetSummary(allMaterials);

            foreach (var item in Items)
                item.UpdateStatus(progress[item.Item], footStore.GetLockerCount, IsUnlocked, owned != null);

            UpdateShown();
            UpdateRoute(progress.Values);
            UpdateUnlocks();
            AllMaterials.Update(footStore.Locker, footStore.Backpack, carrier, carrierStore.SquadCarrierData?.FootItems, GetAllNeeded(), GetUnlocks);

            OnPropertyChanged(nameof(Materials));
            OnPropertyChanged(nameof(Summary));
            OnPropertyChanged(nameof(HasItems));
            CommandManager.InvalidateRequerySuggested();
        }

        /// <summary>The foot materials tab.</summary>
        public FootMaterialsVM AllMaterials { get; }

        private IReadOnlyDictionary<string, IReadOnlyList<MaterialNeed>> GetAllNeeded() =>
            MaterialNeed.Combine(wishlists.Lists.Select(x => (x.Name, GetNeeded(FootMatcher.Match(x, GetComparedGear(x)).Values))));

        private static IReadOnlyDictionary<string, int> GetNeeded(IEnumerable<FootProgress> progress) =>
            progress.SelectMany(FootRequirements.GetCost)
                    .GroupBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(x => x.Key, x => x.Sum(y => y.Value), StringComparer.OrdinalIgnoreCase);

        private bool IsInvited(string engineer) => engineeringStore.GetEngineer(engineer)?.Progress == EngineerProgress.Invited;

        private List<(string Engineer, string Step)> unlockSteps = [];

        private void UpdateUnlocks() =>
            unlockSteps = [.. FootEngineering.Engineers.Where(x => !IsUnlocked(x.Name))
                                                       .SelectMany(x => new[] { IsInvited(x.Name) ? null : x.Invitation, x.Unlock }, (engineer, step) => (engineer.Name, Step: step!))
                                                       .Where(x => x.Step != null)];

        //For every engineer, including any that are already unlocked
        private static readonly string[] allSteps = [.. FootEngineering.Engineers.SelectMany(x => new[] { x.Invitation, x.Unlock }).OfType<string>()];

        //Such as "Bring 5 Push". Some names start with another, like Insight and Insight Entertainment Suite
        private static bool Mentions(string step, string item) =>
            step.Contains(item, StringComparison.OrdinalIgnoreCase)
            && Regex.IsMatch(step, $@"(\d|or|,) {Regex.Escape(item)}s?($|,| or | to )", RegexOptions.IgnoreCase);

        private IReadOnlyList<string> GetUnlocks(string item) =>
            [.. unlockSteps.Where(x => Mentions(x.Step, item)).Select(x => $"{x.Engineer}: {Loc.Get(x.Step)}")];

        private static string GetSummary(IReadOnlyList<FootMaterialVM> materials)
        {
            if (materials.Count == 0)
                return Loc.Get("Nothing needed yet");

            var find = materials.Count(x => x.State == FootMaterialState.Short);
            var carrier = materials.Count(x => x.State == FootMaterialState.Carrier);

            if (find == 0 && carrier == 0)
                return Loc.Get("You have everything");

            var parts = new List<string>();

            if (find > 0)
                parts.Add(Loc.Format($"{find} to find"));
            if (carrier > 0)
                parts.Add(Loc.Format($"{carrier} on your carrier"));

            parts.Add(Loc.Format($"{materials.Count - find - carrier} ready"));
            return string.Join(", ", parts);
        }
        #endregion

        #region Route
        /// <summary>Where to go for everything that isn't done, in order.</summary>
        public IReadOnlyList<WishlistStopVM> Stops { get; private set; } = [];
        /// <summary>What none of the unlocked engineers can do, and who could.</summary>
        public IReadOnlyList<string> Unavailable { get; private set; } = [];
        public bool HasRoute => Stops.Count > 0 || Unavailable.Count > 0;
        public string RouteSummary { get; private set; } = string.Empty;
        public string RouteDetails { get; private set; } = string.Empty;

        private sealed record Work(FootGear Gear, string Modification)
        {
            public string ModificationName => FootEngineering.GetModification(Gear, Modification)?.Name ?? Modification;
        }

        private void UpdateRoute(IEnumerable<FootProgress> progress)
        {
            var left = progress.Where(x => !x.IsDone).Select(x => (Gear: FootEngineering.GetGear(x.Item.Gear)!, Progress: x)).ToList();
            var upgrades = left.Where(x => x.Progress.Grades.Any())
                               .Select(x => x.Progress.Owned == null ? Loc.Format($"New {x.Gear.Name}, upgrade to grade {x.Progress.Item.Grade}") : Loc.Format($"{x.Gear.Name}, upgrade to grade {x.Progress.Item.Grade}"))
                               .GroupBy(x => x)
                               .Select(x => x.Count() > 1 ? $"{x.Key} x{x.Count()}" : x.Key)
                               .ToList();

            var stops = new List<WishlistStopVM>();
            Unavailable = [];
            RouteSummary = string.Empty;
            RouteDetails = string.Empty;

            //Engineers need the slots to be there first
            if (upgrades.Count > 0)
                stops.Add(WishlistStopVM.CreateShop(1, upgrades));

            //Nowhere to start from until the first system is known
            if (sharedData.CurrentSystem?.Position is { } start)
            {
                var ship = sharedData.CurrentShipInfo;
                var hasRange = ship?.JumpRangeFullTank > 0;
                //A record would count the same work on two of the same weapon as one, so each is kept with its position
                var work = left.SelectMany(x => x.Progress.Modifications, (x, modification) => new Work(x.Gear, modification)).Select((x, i) => (Work: x, Index: i)).ToList();
                var offers = FootEngineering.Engineers.Where(x => IsUnlocked(x.Name)).ToDictionary(x => x.Engineer, x => x.Modifications);
                var route = EngineerRoutePlanner.Plan(work, (x, engineer) => offers[engineer].Contains(x.Work.Modification), offers.Keys,
                                                      (start.X, start.Y, start.Z), hasRange ? ship!.JumpRangeFullTank : UnknownJumpRange);

                foreach (var (stop, i) in route.Stops.Select((x, i) => (x, i)))
                    stops.Add(WishlistStopVM.Create(stops.Count + 1, i == 0, stop, Describe(stop.Items.Select(x => x.Work)), hasRange, notification.SetClipboard));

                Unavailable = [.. route.Unavailable.Select(x => x.Work).Distinct()
                                       .Select(x => Loc.Format($"{x.Gear.Name}, {x.ModificationName}: unlock {string.Join(Loc.Get(" or "), FootEngineering.EngineersFor(x.Modification).Select(y => y.Name))}"))];

                if (route.Stops.Count > 0)
                    RouteSummary = Loc.Count(route.Stops.Count, $"{route.Stops.Count} engineer", $"{route.Stops.Count} engineers") + $", {WishlistStopVM.GetTravel(route.TotalDistance, hasRange ? route.TotalJumps : null)}";

                RouteDetails = hasRange ? Loc.Format($"Jumps are for {ship!.Name} with a full tank and no cargo") : Loc.Get("Jumps aren't shown as the ship's jump range isn't known");
            }

            Stops = stops;
            OnPropertyChanged(nameof(Stops));
            OnPropertyChanged(nameof(Unavailable));
            OnPropertyChanged(nameof(HasRoute));
            OnPropertyChanged(nameof(RouteSummary));
            OnPropertyChanged(nameof(RouteDetails));
        }

        private static List<string> Describe(IEnumerable<Work> work) =>
            [.. work.GroupBy(x => x.Gear)
                    .Select(x => $"{x.Key.Name}: {string.Join(", ", x.GroupBy(y => y.ModificationName).Select(y => y.Count() > 1 ? $"{y.Key} x{y.Count()}" : y.Key))}")];
        #endregion

        #region Engineers
        /// <summary>Every on foot engineer, unlocked or not.</summary>
        public IReadOnlyList<EngineerVM> Engineers { get; }
        public string EngineerSummary { get; private set; } = string.Empty;

        private void UpdateEngineers()
        {
            var position = sharedData.CurrentSystem?.Position;

            foreach (var engineer in Engineers)
                engineer.Update(engineeringStore.GetEngineer(engineer.Name), position);

            EngineerSummary = Loc.Format($"{Engineers.Count(x => x.IsUnlocked)} of {Engineers.Count} on foot engineers unlocked");
            OnPropertyChanged(nameof(EngineerSummary));
        }
        #endregion

        private void OnStoreLive(object? sender, bool live)
        {
            if (!live)
                return;

            RunOnUi(() =>
            {
                LoadWishlists();
                UpdateEngineers();
            });
        }

        //Stores go live one at a time, in any order
        private void OnOtherStoreLive(object? sender, bool live)
        {
            if (live)
                OnEngineersUpdated(sender, EventArgs.Empty);
        }

        private void OnDataUpdated(object? sender, EventArgs e) => RunOnUi(Update);
        private void OnCarrierUpdated(object? sender, FleetCarrier carrier) => RunOnUi(Update);

        private void OnEngineersUpdated(object? sender, EventArgs e) => RunOnUi(() =>
        {
            Update();
            UpdateEngineers();
        });

        private void OnCurrentSystemChanged(object? sender, StarSystem? system)
        {
            if (system != null)
                OnEngineersUpdated(sender, EventArgs.Empty);
        }

        //Journal events come from other threads, and the lists belong to the view
        private void RunOnUi(Action action)
        {
            Application.Current?.Dispatcher.InvokeAsync(() =>
            {
                if (!disposed && footStore.IsLive)
                    action();
            });
        }

        public void Dispose()
        {
            if (disposed)
                return;

            disposed = true;
            footStore.StoreLive -= OnStoreLive;
            footStore.LockerUpdated -= OnDataUpdated;
            footStore.GearUpdated -= OnDataUpdated;
            engineeringStore.StoreLive -= OnOtherStoreLive;
            engineeringStore.EngineersUpdated -= OnEngineersUpdated;
            carrierStore.PersonalCarrierStockUpdated -= OnCarrierUpdated;
            carrierStore.SquadCarrierStockUpdated -= OnCarrierUpdated;
            sharedData.CurrentSystemChanged -= OnCurrentSystemChanged;
            sharedData.StoreLive -= OnOtherStoreLive;
        }
    }
}
