using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Models.Spansh;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODMVVM.Commands;
using ODMVVM.Helpers.Mining;
using ODMVVM.Services.GalaxyApi;
using ODMVVM.ViewModels;
using System.Windows.Input;
using Position = ODEliteTracker.Models.Galaxy.Position;

namespace ODEliteTracker.ViewModels.ModelViews.Mining
{
    /// <summary>One of the choices in a list.</summary>
    public sealed record ChoiceVM<T>(T Value, string Name)
    {
        public override string ToString() => Name;
    }

    /// <summary>A kind of ring that can be turned on or off.</summary>
    public sealed class RingChoiceVM(RingKind ring, bool isOn, Action changed) : ODObservableObject
    {
        private bool isOn = isOn;

        public RingKind Ring => ring;
        public string Name => MiningText.GetName(ring);
        public bool IsOn
        {
            get => isOn;
            set
            {
                if (isOn == value)
                    return;
                isOn = value;
                OnPropertyChanged(nameof(IsOn));
                changed();
            }
        }
    }

    /// <summary>A ring with hotspots, and the best place to sell what is mined in it.</summary>
    /// <param name="Station">Null if there is nowhere to sell.</param>
    /// <param name="SellDistance">From the ring to the system to sell in.</param>
    /// <param name="Trip">To the ring and then to where it is sold, in light years.</param>
    public sealed record HotspotRowVM(string System, string Distance, string Ring, string TypeAndArrival, string Reserve, string Hotspots, string Others,
                                      string Power, string PowerState, string Sites, string Price, string? Station, string StationDetail,
                                      string? SellSystem, string SellDistance, long PriceValue, int HotspotCount, double Away, double Trip)
    {
        /// <summary>The system to sell in is another one, so it can be copied too.</summary>
        public bool IsSoldElsewhere => SellSystem is not null && SellSystem != System;
    }

    /// <summary>Finds rings to mine in. Nothing is asked for until it is on screen.</summary>
    public sealed class HotspotFinderVM : ODObservableObject, IDisposable
    {
        private const string LogCategory = "Mining";
        private const int SystemsToFind = 60;
        /// <summary>Each has several systems to sell in, and Spansh is asked about all of them</summary>
        private const int SystemsToAcquireFrom = 25;
        private const int StationsToAsk = 300;
        private const int PriceDays = 30;
        /// <summary>They move and change their prices</summary>
        private const int CarrierDays = 7;

        /// <summary>For changing several filters</summary>
        private static readonly TimeSpan pause = TimeSpan.FromMilliseconds(400);
        private static readonly TimeSpan retryAfter = TimeSpan.FromMinutes(1);

        private readonly GalaxyApiClient service;
        private readonly SpanshClient spansh;
        private readonly SharedDataStore sharedData;
        private readonly Func<MiningViewSettings> settings;
        private readonly AppLogService appLog;
        private CancellationTokenSource? loading;
        private IReadOnlyList<HotspotRowVM> found = [];
        private bool isShown;
        private bool hasLoggedProblem;

        public HotspotFinderVM(GalaxyApiClient service, SpanshClient spansh, SharedDataStore sharedData, Func<MiningViewSettings> settings, Action<string> copy, AppLogService appLog)
        {
            this.service = service;
            this.spansh = spansh;
            this.sharedData = sharedData;
            this.settings = settings;
            this.appLog = appLog;
            CopyCommand = new ODRelayCommand<string>(copy);
            MethodCommand = new ODRelayCommand<MiningMethods>(SetMethod);
            sharedData.CurrentSystemChanged.Subscribe(OnCurrentSystemChanged);
            UpdateRings();
        }

        public void Dispose()
        {
            sharedData.CurrentSystemChanged.Unsubscribe(OnCurrentSystemChanged);
            isShown = false;
            Stop();
        }

        public ICommand CopyCommand { get; }
        public ICommand MethodCommand { get; }

        #region What to mine
        public IReadOnlyList<MiningMineral> Minerals { get; } = [.. MiningGuide.Minerals.Where(x => x.HasHotspots)];

        public MiningMineral SelectedMineral
        {
            get => Minerals.FirstOrDefault(x => x.Symbol == settings().Mineral) ?? Minerals[0];
            set
            {
                if (value is null || value == SelectedMineral)
                    return;
                settings().Mineral = value.Symbol!;
                if (CanUse(settings().Method) == false)
                    settings().Method = CanLaser ? MiningMethods.Laser : MiningMethods.Core;
                settings().Rings = null;
                OnMineralChanged();
            }
        }

        public bool CanLaser => CanUse(MiningMethods.Laser);
        public bool CanCore => CanUse(MiningMethods.Core);
        public bool IsLaser => Method == MiningMethods.Laser;
        public bool IsCore => Method == MiningMethods.Core;
        /// <summary>Laser or core. The other two go with lasers.</summary>
        private MiningMethods Method => CanUse(settings().Method) ? settings().Method : CanLaser ? MiningMethods.Laser : MiningMethods.Core;

        private bool CanUse(MiningMethods method) => SelectedMineral.GetRings(method).Count > 0;

        public string MethodHint => IsLaser
            ? Loc.Get("Mining lasers work on any rock, and pieces break off until it runs out.")
            : Loc.Get("A few rocks have a core full of one mineral. Crack them open with seismic charges.");

        public IReadOnlyList<RingChoiceVM> Rings { get; private set; } = [];
        /// <summary>Why the rings that are on were chosen. Null if they are the only ones.</summary>
        public string? RingHint { get; private set; }
        public bool HasRingHint => RingHint is not null;

        /// <summary>From the guide.</summary>
        internal void Show(MiningMineral mineral) => SelectedMineral = mineral;

        private void SetMethod(MiningMethods method)
        {
            if (method == settings().Method)
                return;
            settings().Method = method;
            settings().Rings = null;
            OnMineralChanged();
        }

        private void OnMineralChanged()
        {
            UpdateRings();
            OnPropertyChanged(string.Empty);
            Load();
        }

        private void UpdateRings()
        {
            var all = SelectedMineral.GetRings(Method);
            var best = SelectedMineral.GetBestRings(Method);
            var chosen = settings().Rings?.Intersect(all).ToList() is { Count: > 0 } kept ? kept : best;
            Rings = [.. all.Select(x => new RingChoiceVM(x, chosen.Contains(x), OnRingsChanged))];
            RingHint = IsCore && best.Count < all.Count
                ? Loc.Format($"{MiningText.GetNames(best)} is picked for you, as {MiningText.GetNames(all.Except(best))} rings are better for lasers. They have cores too.")
                : null;
        }

        private void OnRingsChanged()
        {
            settings().Rings = [.. Rings.Where(x => x.IsOn).Select(x => x.Ring)];
            Load();
        }
        #endregion

        #region Filters
        public IReadOnlyList<ChoiceVM<int>> Reserves { get; } =
        [
            new(0, Loc.Get("Any")),
            new(1, Loc.Get("Pristine only")),
            new(2, Loc.Get("Major or better")),
            new(3, Loc.Get("Common or better")),
            new(4, Loc.Get("Low or better"))
        ];
        public ChoiceVM<int> Reserve { get => Find(Reserves, settings().Reserve); set => Set(value, x => settings().Reserve = x); }

        public IReadOnlyList<ChoiceVM<int>> Arrivals { get; } = [new(0, Loc.Get("Any")), .. new[] { 500, 1000, 2500, 5000, 10000 }.Select(x => new ChoiceVM<int>(x, Loc.Format($"Up to {x:N0} ls")))];
        public ChoiceVM<int> Arrival { get => Find(Arrivals, settings().MaxArrival); set => Set(value, x => settings().MaxArrival = x); }

        public IReadOnlyList<ChoiceVM<int>> HotspotCounts { get; } = [new(1, Loc.Get("Any")), .. new[] { 2, 3, 4, 5 }.Select(x => new ChoiceVM<int>(x, Loc.Format($"{x} or more")))];
        public ChoiceVM<int> HotspotCount { get => Find(HotspotCounts, settings().MinHotspots); set => Set(value, x => settings().MinHotspots = x); }

        /// <summary>How far to go from the ring for a better price.</summary>
        public IReadOnlyList<ChoiceVM<int>> SellRanges { get; } = [new(0, Loc.Get("The same system")), .. new[] { 25, 50, 100, 250, 500, 1000 }.Select(x => new ChoiceVM<int>(x, Loc.Format($"Up to {x:N0} ly")))];
        public ChoiceVM<int> SellRange
        {
            get => Find(SellRanges, settings().SellWithin);
            set
            {
                Set(value, x => settings().SellWithin = x);
                OnPropertyChanged(nameof(IsSellingAround));
            }
        }
        public bool IsSellingAround => settings().SellWithin > 0;

        public IReadOnlyList<ChoiceVM<int>> Demands { get; } = [new(1, Loc.Get("Any")), .. new[] { 100, 500, 1000, 5000 }.Select(x => new ChoiceVM<int>(x, Loc.Format($"{x:N0} or more")))];
        public ChoiceVM<int> Demand { get => Find(Demands, settings().MinDemand); set => Set(value, x => settings().MinDemand = x); }

        public bool LargePadOnly
        {
            get => settings().LargePadOnly;
            set
            {
                settings().LargePadOnly = value;
                Load();
            }
        }

        /// <summary>Only offered without a Powerplay goal, as selling to one is for credits only.</summary>
        public bool IncludeCarriers
        {
            get => settings().IncludeCarriers;
            set
            {
                settings().IncludeCarriers = value;
                Load();
            }
        }

        public IReadOnlyList<ChoiceVM<HotspotSort>> Sorts { get; } = [new(HotspotSort.Distance, Loc.Get("Nearest")), new(HotspotSort.Price, Loc.Get("Best price")), new(HotspotSort.Hotspots, Loc.Get("Most hotspots")), new(HotspotSort.Trip, Loc.Get("Shortest trip"))];
        public ChoiceVM<HotspotSort> Sort
        {
            get => Sorts.First(x => x.Value == settings().Sort);
            set
            {
                if (value is null)
                    return;
                settings().Sort = value.Value;
                UpdateRows();
            }
        }

        private static ChoiceVM<int> Find(IReadOnlyList<ChoiceVM<int>> choices, int value) => choices.FirstOrDefault(x => x.Value == value) ?? choices[0];

        private void Set(ChoiceVM<int>? choice, Action<int> set)
        {
            if (choice is null)
                return;
            set(choice.Value);
            Load();
        }
        #endregion

        #region Powerplay
        public IReadOnlyList<ChoiceVM<MiningGoal>> Goals { get; } =
        [
            new(MiningGoal.None, Loc.Get("None, just mining")),
            new(MiningGoal.Reinforce, Loc.Get("Reinforce your power's systems")),
            new(MiningGoal.Undermine, Loc.Get("Undermine another power")),
            new(MiningGoal.Acquire, Loc.Get("Acquire new systems"))
        ];
        public ChoiceVM<MiningGoal> Goal
        {
            get => Goals.First(x => x.Value == settings().Goal);
            set
            {
                if (value is null || value.Value == settings().Goal)
                    return;
                settings().Goal = value.Value;
                OnPropertyChanged(string.Empty);
                Load();
            }
        }

        public bool HasNoGoal => HasGoal == false;
        public bool HasGoal => settings().Goal != MiningGoal.None;
        public bool IsUndermining => settings().Goal == MiningGoal.Undermine;

        public string GoalHint => settings().Goal switch
        {
            MiningGoal.Reinforce => Loc.Get("Mine in a system that your power controls, and sell in the same system."),
            MiningGoal.Undermine => Loc.Get("Mine in a system that another power controls, and sell in the same system."),
            MiningGoal.Acquire => Loc.Get("Mine in one of your power's systems, and sell in an unoccupied one in range, also called an expansion system. That is within 20 ly of a Fortified system, or 30 ly of a Stronghold."),
            _ => string.Empty
        };

        public IReadOnlyList<string> Powers => MiningText.Powers;
        /// <summary>The commander's own, unless another one was chosen.</summary>
        public string? Power
        {
            get => settings().Power ?? sharedData.CommanderPower;
            set
            {
                if (value is null || value == Power)
                    return;
                settings().Power = value == sharedData.CommanderPower ? null : value;
                OnPropertyChanged(nameof(Power));
                Load();
            }
        }

        public IReadOnlyList<ChoiceVM<string?>> Targets { get; } = [new(null, Loc.Get("Any other power")), .. MiningText.Powers.Select(x => new ChoiceVM<string?>(x, x))];
        public ChoiceVM<string?> Target
        {
            get => Targets.FirstOrDefault(x => x.Value == settings().Target) ?? Targets[0];
            set
            {
                if (value is null)
                    return;
                settings().Target = value.Value;
                Load();
            }
        }

        public bool HideUnsellable
        {
            get => settings().HideUnsellable;
            set
            {
                settings().HideUnsellable = value;
                UpdateRows();
            }
        }
        #endregion

        public IReadOnlyList<HotspotRowVM> Rows { get; private set; } = [];
        public bool HasRows => Rows.Count > 0;
        /// <summary>Far from the bubble there are no powers or resource sites, so those columns would be empty.</summary>
        public bool HasPowers => Rows.Any(x => x.Power.Length > 0);
        public bool HasSites => Rows.Any(x => x.Sites.Length > 0);
        /// <summary>Why there are none, or how many there are.</summary>
        public string Message { get; private set; } = string.Empty;

        internal void SetShown(bool value)
        {
            if (isShown == value)
                return;
            isShown = value;

            if (isShown)
            {
                // The power may only be known since it was made
                OnPropertyChanged(nameof(Power));
                Load();
            }
            else
                Stop();
        }

        private void OnCurrentSystemChanged(object? sender, StarSystem? e) => Load();

        private void Load()
        {
            Stop();
            if (isShown)
                _ = LoadAsync((loading = new()).Token);
        }

        private void Stop()
        {
            loading?.Cancel();
            loading?.Dispose();
            loading = null;
        }

        /// <summary>Goes on trying until it works or something else is wanted.</summary>
        private async Task LoadAsync(CancellationToken token)
        {
            try
            {
                await Task.Delay(pause, token);

                if (sharedData.CurrentSystem?.Position is not { } from)
                {
                    SetFound([], Loc.Get("Your location isn't known yet"));
                    return;
                }
                if (Rings.Any(x => x.IsOn) == false)
                {
                    SetFound([], Loc.Get("Choose at least one type of ring"));
                    return;
                }
                if (HasGoal && Power is null)
                {
                    SetFound([], Loc.Get("Choose your power"));
                    return;
                }

                while (true)
                {
                    try
                    {
                        await FindAsync(from, token);
                        return;
                    }
                    // It throws the same for taking too long as for being cancelled
                    catch (Exception ex) when (token.IsCancellationRequested == false)
                    {
                        if (hasLoggedProblem == false)
                            appLog.Warn(LogCategory, $"The hotspots could not be loaded: {ex.Message}");
                        hasLoggedProblem = true;
                        SetFound([], Loc.Get("The server with the hotspots can't be reached"));
                    }
                    await Task.Delay(retryAfter, token);
                }
            }
            catch (OperationCanceledException) { }
        }

        private async Task FindAsync(Position from, CancellationToken token)
        {
            // What was found before is left until there is something else
            SetFound(found, Loc.Get("Looking for rings"));

            var filters = settings();
            var goal = filters.Goal;
            var mineral = SelectedMineral;
            var query = new HotspotQuery(mineral.Symbol!,
                                         [.. Rings.Where(x => x.IsOn).Select(x => x.Ring)],
                                         filters.Reserve > 0 ? filters.Reserve : null,
                                         filters.MaxArrival > 0 ? filters.MaxArrival : null,
                                         filters.MinHotspots,
                                         goal is MiningGoal.Reinforce or MiningGoal.Acquire ? Power : goal is MiningGoal.Undermine ? filters.Target : null,
                                         goal is MiningGoal.Undermine && filters.Target is null ? Power : null,
                                         goal is MiningGoal.Acquire);

            var systems = await service.GetNearestHotspotsAsync(query, from.X, from.Y, from.Z, goal is MiningGoal.Acquire ? SystemsToAcquireFrom : SystemsToFind, token);
            token.ThrowIfCancellationRequested();

            if (systems.All(query.IsPowerRight) == false)
            {
                // A server that doesn't know about powers leaves the filter out, instead of saying so
                SetFound([], Loc.Get("The server can't search by power at the moment"));
                return;
            }

            if (systems.Count == 0)
            {
                SetFound([], Loc.Get("Nothing found. Try fewer filters"));
                return;
            }

            // Shown without the prices first, as those come from Spansh
            if (goal is MiningGoal.None)
                SetFound(CreateRows(systems, mineral, null), Loc.Get("Looking for prices"));

            var sales = goal is MiningGoal.None && filters.SellWithin > 0
                ? await FindSalesAround(systems, mineral, filters, from, token)
                : await FindSalesIn(systems, mineral, filters, goal, token);
            token.ThrowIfCancellationRequested();

            hasPrices = sales is not null;
            SetFound(CreateRows(systems, mineral, sales), hasPrices ? string.Empty : Loc.Get("Spansh can't be asked for prices at the moment"));
        }

        private bool hasPrices;

        /// <summary>Where to sell what is mined in a system.</summary>
        /// <param name="Distance">From the system it is mined in, in light years.</param>
        private sealed record Sale(SpanshSeller Station, long Price, long Demand, double Distance);

        /// <summary>Stations, and fleet carriers if they are wanted.</summary>
        private static List<BuyerSearch> GetSearches(MiningMineral mineral, MiningViewSettings filters, MiningGoal goal)
        {
            List<BuyerSearch> searches = [new(mineral.MarketName, filters.MinDemand, filters.LargePadOnly, false, PriceDays)];
            if (goal is MiningGoal.None && filters.IncludeCarriers)
                searches.Add(searches[0] with { Carriers = true, Days = CarrierDays });
            return searches;
        }

        // Not everyone can dock at every carrier
        private static bool CanSellAt(SpanshSeller station) => station.IsCarrier == false || station.DockingAccess is null or "All";

        private static SpanshMarketItem? GetItem(SpanshSeller station, MiningMineral mineral) =>
            station.Market?.FirstOrDefault(x => x.Commodity.Equals(mineral.MarketName, StringComparison.OrdinalIgnoreCase));

        /// <summary>The best in the system itself, or in those that it can acquire.</summary>
        private async Task<Dictionary<string, Sale>?> FindSalesIn(IReadOnlyList<HotspotSystem> systems, MiningMineral mineral, MiningViewSettings filters, MiningGoal goal, CancellationToken token)
        {
            IEnumerable<HotspotTarget> GetPlaces(HotspotSystem system) => goal is MiningGoal.Acquire ? system.Acquire ?? [] : [new HotspotTarget(system.System, 0)];

            var names = systems.SelectMany(GetPlaces).Select(x => x.System).Distinct().ToList();
            var asked = await Task.WhenAll(GetSearches(mineral, filters, goal).Select(x => spansh.GetBuyers(x, names, StationsToAsk, token)));
            if (asked.Any(x => x is null))
                return null;

            var best = asked.SelectMany(x => x!).Where(CanSellAt)
                            .Select(x => (Station: x, Item: GetItem(x, mineral))).Where(x => x.Item is not null)
                            .GroupBy(x => x.Station.SystemName, StringComparer.OrdinalIgnoreCase)
                            .ToDictionary(x => x.Key, x => x.MaxBy(y => y.Item!.SellPrice), StringComparer.OrdinalIgnoreCase);

            Dictionary<string, Sale> sales = [];
            foreach (var system in systems)
            {
                if (GetPlaces(system).Where(x => best.ContainsKey(x.System)).OrderByDescending(x => best[x.System].Item!.SellPrice).ThenBy(x => x.Distance).FirstOrDefault() is { } place)
                    sales[system.System] = new(best[place.System].Station, best[place.System].Item!.SellPrice, best[place.System].Item!.Demand, place.Distance);
            }
            return sales;
        }

        /// <summary>The best near each system, or the nearest if there are none that close.</summary>
        private async Task<Dictionary<string, Sale>?> FindSalesAround(IReadOnlyList<HotspotSystem> systems, MiningMineral mineral, MiningViewSettings filters, Position from, CancellationToken token)
        {
            var searches = GetSearches(mineral, filters, MiningGoal.None);

            async Task<SellPage<SpanshSeller>?> Search(SellPoint at, int count, Func<BuyerSearch, Task<IReadOnlyList<SpanshSeller>?>> ask)
            {
                var pages = await Task.WhenAll(searches.Select(ask));
                if (pages.Any(x => x is null))
                    return null;

                // How far the shortest of the lists that were cut goes, for a search for the nearest
                var reach = pages.Where(x => x!.Count >= count).Select(x => x!.Max(y => new SellPoint(y.X, y.Y, y.Z).DistanceTo(at))).DefaultIfEmpty().Min();
                // The list is sorted, so what was left out pays no more than the last
                var cut = pages.Where(x => x!.Count >= count).Select(x => x!.Min(y => GetItem(y, mineral)?.SellPrice ?? 0)).ToList();
                return new([.. pages.SelectMany(x => x!).Where(x => CanSellAt(x) && GetItem(x, mineral) is not null)
                                    .Select(x => new SellOffer<SpanshSeller>(x, new(x.X, x.Y, x.Z), GetItem(x, mineral)!.SellPrice))],
                           cut.Count > 0 ? cut.Max() : null,
                           cut.Count > 0 ? reach : null);
            }

            var finder = new SellFinder<SpanshSeller>(
                (at, range, count) => Search(at, count, x => spansh.GetBestBuyers(x, new Position(at.X, at.Y, at.Z), range, count, token)),
                (at, count) => Search(at, count, x => spansh.GetNearestBuyers(x, new Position(at.X, at.Y, at.Z), count, token)));

            var found = await finder.FindAsync([.. systems.Select(x => new SellPoint(x.X, x.Y, x.Z))], new(from.X, from.Y, from.Z), filters.SellWithin);
            if (found is null)
                return null;

            Dictionary<string, Sale> sales = [];
            for (var i = 0; i < systems.Count; i++)
            {
                if (found[i] is { } best)
                    sales[systems[i].System] = new(best.Offer.Station, best.Offer.Price, GetItem(best.Offer.Station, mineral)!.Demand, best.Distance);
            }
            return sales;
        }

        private static List<HotspotRowVM> CreateRows(IReadOnlyList<HotspotSystem> systems, MiningMineral mineral, Dictionary<string, Sale>? sales)
        {
            List<HotspotRowVM> rows = [];
            foreach (var system in systems)
            {
                var sale = sales?.GetValueOrDefault(system.System);
                var station = sale?.Station;
                var details = new List<string>();

                if (station is not null)
                {
                    if (station.IsCarrier)
                        details.Add(Loc.Get("fleet carrier"));
                    details.Add(Loc.Format($"{station.Arrival:N0} ls"));
                    details.Add(Loc.Format($"wants {sale!.Demand:N0} t"));
                    if (station.MarketUpdated is { } updated)
                        details.Add(MiningText.GetAge(updated));
                    if (station.HasLargePad == false)
                        details.Add(Loc.Get("no large pad"));
                }

                foreach (var ring in system.Rings)
                {
                    var others = ring.Minerals.Where(x => x.Key != mineral.Symbol).OrderByDescending(x => x.Value)
                                              .Select(x => $"{MiningGuide.Minerals.FirstOrDefault(y => y.Symbol == x.Key)?.Name ?? x.Key} {x.Value}");

                    rows.Add(new(system.System,
                                 Loc.Format($"{system.Distance:N1} ly"),
                                 ring.Ring.StartsWith(system.System + " ", StringComparison.OrdinalIgnoreCase) ? ring.Ring[(system.System.Length + 1)..] : ring.Ring,
                                 ring.Arrival is { } arrival ? $"{MiningText.GetTypeName(ring.Type)}, {Loc.Format($"{arrival:N0} ls")}" : MiningText.GetTypeName(ring.Type),
                                 MiningText.GetReserveName(ring.Reserve),
                                 $"{ring.Hotspots:N0}",
                                 string.Join("\n", others),
                                 system.Power ?? string.Empty,
                                 MiningText.GetPowerState(system.PowerState),
                                 string.Join(", ", (system.Sites ?? []).Select(MiningText.GetSiteName)),
                                 sale is not null ? $"{sale.Price:N0} cr" : string.Empty,
                                 station?.Name,
                                 string.Join(", ", details),
                                 station?.SystemName,
                                 sale is null ? string.Empty : station!.SystemName == system.System ? Loc.Get("same system") : Loc.Format($"{sale.Distance:N1} ly"),
                                 sale?.Price ?? 0,
                                 ring.Hotspots,
                                 system.Distance,
                                 sale is null ? double.MaxValue : system.Distance + sale.Distance));
                }
            }
            return rows;
        }

        private string note = string.Empty;

        private void SetFound(IReadOnlyList<HotspotRowVM> rows, string message)
        {
            found = rows;
            note = message;
            UpdateRows();
        }

        private void UpdateRows()
        {
            var rows = HasGoal && HideUnsellable && hasPrices ? found.Where(x => x.Station is not null) : found;

            Rows = settings().Sort switch
            {
                HotspotSort.Price => [.. rows.OrderByDescending(x => x.PriceValue).ThenBy(x => x.Away)],
                HotspotSort.Trip => [.. rows.OrderBy(x => x.Trip).ThenBy(x => x.Away)],
                HotspotSort.Hotspots => [.. rows.OrderByDescending(x => x.HotspotCount).ThenBy(x => x.Away)],
                _ => [.. rows]
            };
            Message = note.Length > 0 ? note
                : Rows.Count == 0 ? Loc.Get("None of the nearest can be sold where it has to be. Try less demand, or show them all")
                : Loc.Count(Rows.Count, $"{Rows.Count:N0} ring, the nearest to you", $"{Rows.Count:N0} rings, the nearest to you");
            OnPropertyChanged(nameof(Rows));
            OnPropertyChanged(nameof(HasRows));
            OnPropertyChanged(nameof(Message));
        }
    }
}
