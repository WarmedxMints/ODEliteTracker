using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Spansh;
using ODEliteTracker.Services;
using ODMVVM.Commands;
using ODMVVM.Helpers;
using ODMVVM.Helpers.Engineering;
using ODMVVM.ViewModels;
using System.Windows.Input;
using Position = ODEliteTracker.Models.Galaxy.Position;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    /// <summary>A station to buy something at, or to use the broker at.</summary>
    /// <param name="Detail">Such as how many it had, when, and for how much.</param>
    /// <param name="HasEnough">Whether that was as many as are needed.</param>
    public sealed record SellerVM(string Name, string Distance, string Detail, bool HasEnough, bool NoLargePad, ICommand CopyCommand);

    /// <summary>Where to buy one commodity.</summary>
    /// <param name="Message">Shown if there are no sellers, otherwise null.</param>
    /// <param name="CarriersNote">Null if fleet carriers weren't looked for.</param>
    public sealed record CommoditySellersVM(string Name, IReadOnlyList<SellerVM> Sellers, string? Message, string? CarriersNote, IReadOnlyList<SellerVM> Carriers);

    /// <summary>Finds where to buy what a broker wants, and the shortest trip to get it and use a broker.</summary>
    public sealed class BrokerSellersVM : ODObservableObject
    {
        //How many to ask Spansh for, and to show
        private const int askCount = 5;
        private const int showCount = 3;
        //Carriers move, so they are only for when the stations are further than this from the nearest broker
        private const int farAway = 500;
        private const int carrierDays = 30;

        private readonly BrokerItem item;
        private readonly SpanshClient spansh;
        private readonly Action<string> copy;

        private Position? position;
        private string? system;
        private Func<string, CommodityStock> owned = _ => default;

        public BrokerSellersVM(BrokerItem item, SpanshClient spansh, Action<string> copy)
        {
            this.item = item;
            this.spansh = spansh;
            this.copy = copy;
            FindCommand = new ODRelayCommand(_ => _ = Find(), _ => position != null && !IsFinding);
        }

        public ICommand FindCommand { get; }
        public bool HasCommodities => item.Commodities.Length > 0;
        public bool IsFinding { get; private set; }

        /// <summary>Such as "Shortest trip from Sol, 120 ly". Null if there isn't one.</summary>
        public string? TripTitle { get; private set; }
        public IReadOnlyList<SellerVM> Trip { get; private set; } = [];
        /// <summary>Where the distances are from.</summary>
        public string? ListTitle { get; private set; }
        public IReadOnlyList<CommoditySellersVM> Commodities { get; private set; } = [];

        /// <summary>The broker at the end of the trip. Null until there is one.</summary>
        public BrokerStation? Broker { get; private set; }
        public event Action? BrokerChanged;

        public void Update(Func<string, CommodityStock> owned) => this.owned = owned;

        /// <summary>What was found is kept, as it is needed while flying there.</summary>
        public void SetPosition(Position? position, string? system)
        {
            this.position = position;
            this.system = system;
        }

        private async Task Find()
        {
            if (position is not { } start || IsFinding || BrokerStations.GetNearest(item.SoldAt, start.X, start.Y, start.Z, 1).FirstOrDefault() is not { } nearest)
                return;

            var from = system;
            Clear();
            IsFinding = true;
            OnPropertyChanged(string.Empty);

            try
            {
                var wanted = item.Commodities.Select(x => (Name: EliteCommodityHelpers.GetCommodityFromPartial(x.FDEVName, x.FDEVName).EnglishName, x.Count, Missing: x.Count - owned(x.FDEVName).Total)).ToList();
                var missing = wanted.Where(x => x.Missing > 0).ToDictionary(x => x.Name, x => x.Missing);
                var names = wanted.Select(x => x.Name).ToList();

                var found = new Dictionary<(string, string), SpanshSeller>();
                var failed = new HashSet<string>();

                await Task.WhenAll(AddSellers(names, start, found, failed), AddSellers(names, GetPosition(nearest), found, failed));
                var trip = FindTrip(start, missing, found);

                //There can be better ones around a broker that is nowhere near either
                if (trip != null && trip.Broker != nearest)
                {
                    await AddSellers(names, GetPosition(trip.Broker), found, failed);
                    trip = FindTrip(start, missing, found);
                }

                var broker = trip?.Broker ?? nearest;
                var lists = await Task.WhenAll(wanted.Select(x => CreateList(x.Name, Math.Max(1, x.Missing > 0 ? x.Missing : x.Count), broker, nearest, found.Values, failed.Contains(x.Name))));

                if (trip is { Stops.Count: > 0 })
                {
                    TripTitle = from == null ? Loc.Format($"Shortest trip, {trip.Length:N0} ly in all") : Loc.Format($"Shortest trip from {from}, {trip.Length:N0} ly in all");
                    Trip = CreateTrip(trip, start, missing, found);
                    Broker = broker;
                }

                ListTitle = Loc.Format($"Nearest to {broker.System}");
                Commodities = lists;
            }
            finally
            {
                IsFinding = false;
                OnPropertyChanged(string.Empty);
                BrokerChanged?.Invoke();
                CommandManager.InvalidateRequerySuggested();
            }
        }

        private void Clear()
        {
            TripTitle = null;
            Trip = [];
            ListTitle = null;
            Commodities = [];
            Broker = null;
            BrokerChanged?.Invoke();
        }

        private async Task AddSellers(IEnumerable<string> commodities, Position around, Dictionary<(string, string), SpanshSeller> found, HashSet<string> failed)
        {
            var results = await Task.WhenAll(commodities.Select(async x => (Name: x, Sellers: await spansh.GetSellers(x, around, askCount))));

            foreach (var (name, sellers) in results)
            {
                if (sellers == null)
                    failed.Add(name);

                foreach (var seller in sellers ?? [])
                    found[(seller.SystemName, seller.Name)] = seller;
            }
        }

        private BrokerTrip? FindTrip(Position start, Dictionary<string, int> missing, Dictionary<(string, string), SpanshSeller> found) =>
            BrokerTrip.Find(item.SoldAt, start.X, start.Y, start.Z, missing, [.. found.Values.Select(x => new CommoditySeller(x.SystemName, x.Name, x.X, x.Y, x.Z, x.Arrival,
                missing.Keys.ToDictionary(name => name, name => GetMarket(x, name)?.Supply ?? 0)))]);

        private List<SellerVM> CreateTrip(BrokerTrip trip, Position start, Dictionary<string, int> missing, Dictionary<(string, string), SpanshSeller> found)
        {
            var stops = new List<SellerVM>();
            var last = start;

            foreach (var stop in trip.Stops)
            {
                var seller = found[(stop.Seller.System, stop.Seller.Name)];
                stops.Add(new($"{seller.SystemName} / {seller.Name}", GetDistance(seller, last), Loc.Format($"Buy {string.Join(", ", stop.Buys)}"),
                              stop.Buys.All(x => stop.Seller.Stock[x] >= missing[x]), !seller.HasLargePad, new ODRelayCommand(_ => copy(seller.SystemName))));
                last = new(seller.X, seller.Y, seller.Z);
            }

            stops.Add(new($"{trip.Broker.System} / {trip.Broker.Name}", $"{trip.Broker.DistanceFrom(last.X, last.Y, last.Z):N1} ly, {trip.Broker.Arrival:N0} ls",
                          Loc.Get("Use the technology broker"), true, false, new ODRelayCommand(_ => copy(trip.Broker.System))));
            return stops;
        }

        private async Task<CommoditySellersVM> CreateList(string name, int needed, BrokerStation broker, BrokerStation nearest, IEnumerable<SpanshSeller> found, bool failed)
        {
            var selling = found.Where(x => GetMarket(x, name)?.Supply > 0).ToList();
            var message = selling.Count > 0 ? null : failed ? Loc.Get("Spansh could not be reached") : Loc.Get("Spansh knows of no station selling this");
            string? note = null;
            List<SellerVM> carriers = [];

            if (!failed && !selling.Any(x => nearest.DistanceFrom(x.X, x.Y, x.Z) <= farAway))
            {
                var around = await spansh.GetCarrierSellers(name, GetPosition(nearest), farAway, carrierDays, askCount);
                carriers = [.. (around ?? []).Where(x => x.DockingAccess is null or "All").Take(showCount).Select(x => CreateSeller(x, name, needed, GetPosition(nearest)))];
                note = around == null ? null
                    : carriers.Count > 0 ? Loc.Format($"Fleet carriers near {nearest.System}. They can move or sell out, so check first.")
                    : Loc.Format($"No fleet carriers within {farAway} ly of {nearest.System} have been seen selling it in the last {carrierDays} days");
            }

            return new(name, [.. selling.OrderBy(x => broker.DistanceFrom(x.X, x.Y, x.Z)).Take(showCount).Select(x => CreateSeller(x, name, needed, GetPosition(broker)))], message, note, carriers);
        }

        private SellerVM CreateSeller(SpanshSeller seller, string commodity, int needed, Position from)
        {
            var market = GetMarket(seller, commodity);
            var supply = market?.Supply ?? 0;

            return new($"{seller.SystemName} / {seller.Name}",
                       GetDistance(seller, from),
                       Loc.Format($"{supply:N0} in stock on {seller.MarketUpdated?.ToLocalTime():d}, {market?.BuyPrice ?? 0:N0} cr each"),
                       supply >= needed,
                       !seller.HasLargePad,
                       new ODRelayCommand(_ => copy(seller.SystemName)));
        }

        private static SpanshMarketItem? GetMarket(SpanshSeller seller, string commodity) => seller.Market?.Find(x => x.Commodity == commodity);

        private static Position GetPosition(BrokerStation broker) => new(broker.X, broker.Y, broker.Z);

        private static string GetDistance(SpanshSeller seller, Position from) =>
            $"{Math.Sqrt(Math.Pow(seller.X - from.X, 2) + Math.Pow(seller.Y - from.Y, 2) + Math.Pow(seller.Z - from.Z, 2)):N1} ly, {seller.Arrival:N0} ls";
    }
}
