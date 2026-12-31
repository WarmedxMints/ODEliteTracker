using EliteJournalReader;
using Microsoft.Extensions.DependencyInjection;
using ODEliteTracker.Database.DTOs;
using ODEliteTracker.Extensions;
using ODEliteTracker.Helpers;
using ODEliteTracker.Models;
using ODEliteTracker.Models.BGS;
using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Missions;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels;
using ODEliteTracker.ViewModels.ModelViews.BGS;
using ODExobiology;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Helpers;
using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ODEliteTracker.WebServer
{
    public enum ServiceTypes
    {
        Massacre,
        Trade,
        Colonisation,
        Bgs
    }
    /// <summary>
    /// Builds read-only snapshots of store data for the web UI.
    /// Every method must be called on the UI thread, which is the thread the existing view models
    /// read the stores from. Nothing here mutates a store.
    /// </summary>
    public sealed class WebSnapshotBuilder(SharedDataStore shared,
                                             IServiceProvider services,
                                             SettingsStore settings,
                                             IManageJournalEvents journalManager,
                                             MainViewModel mainView,
                                             LoadingViewModel loadingView,
                                             AppLogService log)
    {
        private readonly AppLogService log = log;
        private readonly IServiceProvider services = services;
        private readonly IManageJournalEvents journalManager = journalManager;
        private readonly MainViewModel mainView = mainView;
        private readonly LoadingViewModel loadingView = loadingView;
        private MassacreMissionStore? massacre;
        private TradeMissionStore? trade;
        private ColonisationStore? colonisation;
        private BGSDataStore? bgs;
        private string? CurrentCommander => journalManager.SelectedCommander?.Name;
        // ---------------------------------------------------------------- status
        /// <summary>
        /// True once the shared store has finished loading journal history. The per-tab stores are loaded on demand
        /// the first time their tab is requested, and their endpoints return 503 until they are live.
        /// </summary>
        public bool IsLive => shared.IsLive;

        public StatusDto Status() =>
            new(App.AppVersion.ToString(), IsLive ? $"{shared.CurrentSystem?.Name} | {CurrentCommander}" : null, IsLive, DateTime.UtcNow);

        private static readonly TimeSpan StoreLoadTimeout = TimeSpan.FromSeconds(60);

        // Number of stores currently being loaded for the web UI. The app's loading screen is shown while this
        // is above zero, so overlapping loads (two browsers on different tabs) close it only when the last one ends.
        private int activeLoads;

        /// <summary>
        /// Creates the store for <paramref name="type"/> (which registers it with the journal manager and starts
        /// its history load) and shows the app's loading screen until it is live.
        /// Called fire-and-forget on the UI thread; continuations stay on the UI thread.
        /// </summary>
        private async Task LoadService(ServiceTypes type)
        {
            try
            {
                LogProcessorBase logProcessor;

                switch (type)
                {
                    case ServiceTypes.Massacre:
                        massacre = services.GetRequiredService<MassacreMissionStore>();
                        logProcessor = massacre;
                        break;
                    case ServiceTypes.Trade:
                        trade = services.GetRequiredService<TradeMissionStore>();
                        logProcessor = trade;
                        break;
                    case ServiceTypes.Colonisation:
                        colonisation = services.GetRequiredService<ColonisationStore>();
                        logProcessor = colonisation;
                        break;
                    case ServiceTypes.Bgs:
                        bgs = services.GetRequiredService<BGSDataStore>();
                        logProcessor = bgs;
                        break;
                    default:
                        return;
                }

                // Already live: the app created it earlier (its tab was opened in the app), so there is nothing to wait for.
                // UI disabled: the app is on its own loading screen and the store joins that load.
                if (logProcessor.IsLive || mainView.UiEnabled == false)
                    return;

                if (activeLoads++ == 0)
                    loadingView.StartLoading(this);
                try
                {
                    var timeout = DateTime.UtcNow + StoreLoadTimeout;
                    while (!logProcessor.IsLive && DateTime.UtcNow < timeout)
                        await Task.Delay(100);
                }
                finally
                {
                    if (--activeLoads == 0)
                        loadingView.FinishLoading(this);
                }
            }
            catch (Exception ex)
            {
                // Fire-and-forget caller: log here so a failure isn't silently swallowed.
                log.Error("Web Server", $"Failed to load {type} store: {ex.Message}", ex);
            }
        }
        // ---------------------------------------------------------------- massacre
        public MassacreDto? Massacre()
        {
            if (massacre == null)
            {
                _= LoadService(ServiceTypes.Massacre);
                return null;
            }

            if (massacre.IsLive == false)
                return null;

            var active = massacre.Missions.Where(x => x.CurrentState < MissionState.Completed).ToList();

            var stacks = active
                .GroupBy(x => (x.IssuingFaction, x.TargetFaction, x.TargetSystem))
                .Select(g => new
                {
                    g.Key,
                    Missions = g.ToList(),
                    Kills = g.Sum(m => m.Kills),
                    KillCount = g.Sum(m => m.KillCount),
                    Remaining = g.Sum(m => m.KillCount - m.Kills),
                    Reward = g.Sum(m => (long)m.Reward)
                })
                .ToList();

            var dtos = stacks.Select(s =>
            {
                var best = stacks.Where(o => o.Key.TargetFaction == s.Key.TargetFaction && o.Key.TargetSystem == s.Key.TargetSystem)
                                 .Max(o => o.Kills);
                return new MassacreStackDto(
                    s.Key.IssuingFaction, s.Key.TargetFaction, s.Key.TargetSystem,
                    s.Missions.Count, s.Reward, s.KillCount, s.Remaining, best - s.Kills,
                    [.. s.Missions.OrderBy(m => m.Expiry).Select(m => new MassacreMissionDto(
                        m.MissionID, m.Target, m.TargetFaction, m.KillCount, m.Kills, m.Reward, m.Wing, m.Expiry,
                        m.OriginSystemName, m.OriginStationName, m.CurrentState.ToString()))]);
            })
            .OrderBy(x => x.TargetSystem).ThenBy(x => x.TargetFaction).ThenBy(x => x.Issuer)
            .ToList();

            var factions = stacks
                .GroupBy(s => (s.Key.TargetFaction, s.Key.TargetSystem))
                .Select(g => new MassacreFactionDto(g.Key.TargetFaction, g.Key.TargetSystem,
                    g.Sum(x => x.Missions.Count), g.Sum(x => x.Reward), g.Max(x => x.Remaining)))
                .OrderBy(x => x.TargetSystem).ThenBy(x => x.TargetFaction)
                .ToList();

            return new MassacreDto(dtos, factions, stacks.Sum(x => x.Reward), active.Count);
        }

        // ---------------------------------------------------------------- trade
        private static string TradeType(string? name)
        {
            if (name is null) return "Unknown";
            if (name.StartsWith("Mission_Mining", StringComparison.OrdinalIgnoreCase)) return "Mining";
            if (name.StartsWith("Mission_Delivery", StringComparison.OrdinalIgnoreCase)) return "Delivery";
            if (name.StartsWith("Mission_Collect", StringComparison.OrdinalIgnoreCase)) return "Source And Return";
            return "Unknown";
        }

        private static TradeMissionDto ToDto(TradeMission m)
        {
            var type = TradeType(m.Name);
            var ready = type == "Delivery" ? m.Count - m.ItemsCollected <= 0 : m.Count - m.ItemsDelivered <= 0;
            return new TradeMissionDto(m.MissionID, type, m.Commodity_Localised, m.Count, m.ItemsCollected, m.ItemsDelivered,
                m.Reward, m.Wing, m.Expiry, m.OriginSystemName, m.OriginStationName, m.DestinationSystem, m.DestinationStation,
                ready, m.CurrentState.ToString());
        }

        public TradeDto? Trade()
        {
            if (trade == null)
            {
                _ = LoadService(ServiceTypes.Trade);
                return null;
            }

            if (trade.IsLive == false)
                return null;

            var all = trade.Missions.ToList();
            var active = all.Where(x => x.CurrentState < MissionState.Completed).ToList();

            var commodities = active
                .GroupBy(x => x.Commodity_Localised)
                .Select(g =>
                {
                    var count = g.Sum(m => m.Count);
                    var delivered = g.Sum(m => m.ItemsDelivered);
                    var value = g.Sum(m => (long)m.Reward);
                    return new TradeCommodityDto(g.Key, g.Count(), count, delivered, count - delivered, value,
                        count > 0 ? value / count : 0);
                })
                .OrderBy(x => x.Commodity)
                .ToList();

            var stations = active
                .OrderBy(x => x.OriginSystemName).ThenBy(x => x.OriginStationName)
                .GroupBy(x => (x.OriginSystemName, x.OriginStationName))
                .Select(g => new TradeStationDto(g.Key.OriginSystemName, g.Key.OriginStationName, g.Count(),
                    g.Sum(m => (long)m.Reward), [.. g.OrderBy(m => m.Expiry).Select(ToDto)]))
                .ToList();

            var completed = all.Where(x => x.CurrentState == MissionState.Completed)
                               .OrderByDescending(x => x.CompletionTime)
                               .Take(50)
                               .Select(ToDto)
                               .ToList();

            return new TradeDto(commodities, stations, completed, active.Sum(x => (long)x.Reward));
        }

        // ---------------------------------------------------------------- colonisation
        private static ColonisationResourceDto ToDto(ConstructionResource r)
        {
            var details = EliteCommodityHelpers.GetCommodityDetails(r.FDEVName);
            return new ColonisationResourceDto(r.LocalName ?? details.EnglishName, details.EnglishCategory,
                r.RequiredAmount, r.ProvidedAmount, r.RequiredAmount - r.ProvidedAmount, r.Payment);
        }

        public ColonisationDto? Colonisation()
        {
            if (colonisation == null)
            {
                _ = LoadService(ServiceTypes.Colonisation);
                return null;
            }

            if (colonisation.IsLive == false)
                return null;

            var shoppingKeys = colonisation.ShoppingList.ToList();
            var depots = colonisation.Depots.Where(x => !x.Inactive).Where(x => !x.Complete).ToList();

            var depotDtos = new List<ColonisationDepotDto>();
            var shopping = new Dictionary<string, (string Category, int Req, int Prov, int Pay)>();

            foreach (var d in depots)
            {
                // Same rule as the Colonisation view: inactive depots only show while unfinished.
                if (d.Inactive && d.Progress >= 1)
                    continue;

                // ShoppingList tuples are (MarketID, SystemAddress), same as the depot dictionary key.
                var inList = shoppingKeys.Contains(Tuple.Create(d.MarketID, d.SystemAddress));

                var resources = d.Resources.Select(ToDto)
                                           .Where(x => x.Remaining > 0)
                                           .OrderBy(x => x.Category).ThenBy(x => x.Name)
                                           .ToList();

                depotDtos.Add(new ColonisationDepotDto(d.MarketID, d.SystemName, d.StationNameSplit, d.Progress,
                    d.Complete, d.Failed, d.Inactive, inList, resources.Sum(x => x.Remaining), resources));

                if (inList)
                {
                    foreach (var r in d.Resources)
                    {
                        var dto = ToDto(r);
                        shopping.TryGetValue(dto.Name, out var cur);
                        shopping[dto.Name] = (dto.Category, cur.Req + dto.Required, cur.Prov + dto.Provided, dto.Payment);
                    }
                }
            }

            var shoppingList = shopping
                .Select(kv => new ColonisationResourceDto(kv.Key, kv.Value.Category, kv.Value.Req, kv.Value.Prov,
                    kv.Value.Req - kv.Value.Prov, kv.Value.Pay))
                .Where(x => x.Remaining > 0)
                .OrderBy(x => x.Category).ThenBy(x => x.Name)
                .ToList();

            return new ColonisationDto(depotDtos, shoppingList);
        }

        // ---------------------------------------------------------------- BGS
        public BgsDto? Bgs(string? tickId, bool showAll)
        {
            if (bgs == null)
            {
                _ = LoadService(ServiceTypes.Bgs);
                return null;
            }

            if (bgs.IsLive == false)
                return null;

            var ticks = bgs.TickData.OrderByDescending(x => x.Time).ToList();
            var tickDtos = ticks.Select(t =>
            {
                var vm = new TickDataVM(t);
                return new BgsTickDto(t.Id, vm.Time, vm.LocalTime, t.ManualTick);
            }).ToList();

            var selected = ticks.FirstOrDefault(x => string.Equals(x.Id, tickId)) ?? ticks.FirstOrDefault();
            if (selected is null)
                return new BgsDto(tickDtos, null, []);

            // Do not use BGSDataStore.GetTickInfo here: it changes the store's selected tick.
            var window = new TickContainer(bgs.TickData).GetTickFromTo(selected.Id);

            var missions = bgs.Missions
                .Where(x => window.TimeWithinTick(x.CompletionTime)
                         && (x.CurrentState == MissionState.Completed || x.CurrentState == MissionState.Failed))
                .ToList();

            var tickSystems = new List<BGSTickSystem>();
            foreach (var sys in bgs.Systems.ToList())
            {
                var ts = sys.GetBGSTickSystem(window);
                if (ts != null)
                    tickSystems.Add(ts);
            }

            var ignored = bgs.BGSIgnoredSystems.ToList();
            var vms = tickSystems.Select(x => new BGSTickSystemVM(x, !ignored.Any(i => i.Address == x.Address)))
                                 .ToList();

            // Mirror BGSViewModel.PopulateSystems
            foreach (var mission in missions)
            {
                switch (mission.CurrentState)
                {
                    case MissionState.Completed:
                        if (mission.FactionEffects is null)
                            break;
                        foreach (var effect in mission.FactionEffects)
                            foreach (var inf in effect.Influence)
                            {
                                var f = vms.FirstOrDefault(x => x.Address == inf.SystemAddress)?
                                           .Factions.FirstOrDefault(x => string.Equals(x.Name, effect.FactionName));
                                if (f != null)
                                    f.InfPlus += inf.Influence;
                            }
                        break;
                    case MissionState.Failed:
                        var fail = vms.FirstOrDefault(x => x.Address == mission.OriginSystemAddress)?
                                      .Factions.FirstOrDefault(x => string.Equals(x.Name, mission.IssuingFaction));
                        if (fail != null)
                            fail.Failed++;
                        break;
                }
            }

            var currentAddress = bgs.CurrentSystem?.Address ?? 0;

            var systems = vms
                .OrderByDescending(x => x.Address == currentAddress)
                .ThenBy(x => x.Name)
                .Where(x => showAll || x.HasData || x.Address == currentAddress)
                .Select(x => new BgsSystemDto(x.NonUpperName, x.Address, x.Population, x.ControllingFaction, x.Security,
                    x.SystemAllegiance, x.Power, x.HasData, x.HasConflict, x.Conflicts.Count, x.Address == currentAddress,
                    !ignored.Any(i => i.Address == x.Address),
                    [.. x.Factions.Select(f => new BgsFactionDto(f.Name, f.FactionState, f.Government, f.Influence,
                        f.InfPluses, f.BountyVouchers, f.BondVouchers, f.MissionsFailed, f.Murders, f.CartoData,
                        f.Sales?.Value ?? 0, f.Sales?.Count ?? 0, f.Purchases?.Value ?? 0, f.Purchases?.Count ?? 0,
                        f.SearchAndRescue?.Total ?? 0, f.Wars?.Total ?? 0, f.HasData(), f.SquadronFaction))]))
                .ToList();

            return new BgsDto(tickDtos, selected.Id, systems);
        }

        // ---------------------------------------------------------------- exploration
        private static string BodyKind(SystemBody b) =>
            b.IsStar ? b.StarType.GetEnumDescription() : b.IsPlanet ? b.PlanetClass.GetEnumDescription() : "Other";

        private OrganicDto ToDto(OrganicScanItem o, SystemBody body)
        {
            var confirmed = o.Variants.FirstOrDefault(x => x.Confirmed);
            string variant;
            if (confirmed is not null)
                variant = confirmed.Colour == VariantColours.Unknown ? confirmed.EnglishName : confirmed.Colour.ToString();
            else
                variant = string.Join(" / ", o.Variants.Where(x => x.Colour != VariantColours.Unknown)
                                                        .Select(x => x.Colour.ToString()).Distinct());

            var range = o.Info is null ? string.Empty
                : settings.ExplorationViewSettings.DistanceUnit == Distance.Miles
                    ? $"{o.Info.ColonyRange * 3.280839895:N0} ft"
                    : $"{o.Info.ColonyRange:N0} m";

            return new OrganicDto(o.GenusEnglish, o.SpeciesEnglish, variant, confirmed is not null, range,
                o.ScanStage.ToString(), o.DataState.ToString(),
                OrganicValue(o, body),
                // Same rules as OrganicScanItemViewModel.UnConfirmed and IsLessLikely, which are both greyed
                o.IsLessLikely || o.ScanStage == OrganicScanStage.Prediction && body.ScanState == ScanState.Dss);
        }

        // Same rule as OrganicScanItemViewModel.HasFirstBonus. One that isn't sampled has no scan time, so TotalValue would use the old bonus
        private long OrganicValue(OrganicScanItem o, SystemBody body)
        {
            if (o.ScanStage > OrganicScanStage.Codex)
                return o.TotalValue;
            return body.WasFootfalled || settings.ExoViewSettings.ShowBaseValues ? o.Value : o.Value * 5L;
        }

        // Same rules as SystemBodyVM.Value / Valuable / Status / WasMapped / IsHighValueExo.
        // SystemBodyVM needs an owning StarSystemVM, so the rules are repeated here rather than building view models.
        private string BodyStatus(SystemBody b)
        {
            var view = settings.ExplorationViewSettings;
            ulong value = b.MappedValue > 0 ? b.MappedValue : b.EstimatedValue > 0 ? b.EstimatedValue : 100;
            var valuable = value > view.WorthMappingValue;

            DiscoveryStatus status;
            if (b.BodyDataState == DataState.SoldDSS)
                status = DiscoveryStatus.MappedAndSold;
            else if (b.BodyDataState == DataState.SoldFSS && valuable && b.ScanState < ScanState.Dss)
                status = DiscoveryStatus.WorthMapping;
            else if (b.ScanState == ScanState.Dss)
                status = DiscoveryStatus.MappedByUser;
            else if (b.ScanState < ScanState.Fss)
                status = b.KnownToApi ? DiscoveryStatus.Discovered : DiscoveryStatus.UnDiscovered;
            else if (b.MappedValue >= view.WorthMappingValue)
                status = DiscoveryStatus.WorthMapping;
            else if (b.WasDiscovered || b.WasMapped || b.BodyDataState == DataState.SoldFSS)
                status = DiscoveryStatus.Discovered;
            else
                status = DiscoveryStatus.UnDiscovered;
            return status.ToString();
        }

        private static bool BodyWasMapped(SystemBody b) =>
            b.IsStar || b.NonBody || b.ScanState < ScanState.Fss || b.WasMapped;

        // The page is in English
        private static readonly CultureInfo webCulture = CultureInfo.GetCultureInfo("en-GB");

        // Same figures as SystemBodyVM.OrganicValues
        private string BioValueRange(SystemBody b)
        {
            if (b.OrganicScanItems is null || b.OrganicScanItems.Count == 0)
                return string.Empty;
            var (min, max) = b.GetExoValueRange(settings.ExoViewSettings.ShowBaseValues, b.WasFootfalled);
            if (min == max)
                return EliteHelpers.FormatNumber(max, webCulture);
            return $"{EliteHelpers.FormatNumber(min, webCulture)} - {EliteHelpers.FormatNumber(max, webCulture)}";
        }

        // Same order as the app's current system grid: see ExplorationCurrentSystemControl.SortCurrentSystemBodiesGrid
        // and the SystemBodyVM properties it sorts on, which are repeated here.
        private IEnumerable<SystemBody> SortBodies(IEnumerable<SystemBody> bodies)
        {
            var view = settings.ExplorationViewSettings;
            var dir = view.SortDirection;
            var reverse = dir == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending;

            // Put the bodies in body ID order first, then sort on the keys below. OrderBy is stable, so bodies that
            // tie on every key keep body ID order and do not swap around between refreshes.
            // (Body ID must not be the first key: it is unique, so no key after it would ever be used.)
            IOrderedEnumerable<SystemBody> q = bodies.OrderBy(b => b.BodyId).ToList().OrderBy(_ => 0);

            if (view.ExcludeStarsFromSorting)
                q = q.ThenBy(b => b.IsStar);
            if (view.ExcludeNonBodies)
                q = q.ThenBy(b => !b.IsPlanet && !b.IsStar);
            // Always put API bodies below scanned ones
            q = q.ThenBy(b => b.ScanState is ScanState.SpanshSystemApi or ScanState.SpanshDumpApi);

            return view.BodySortingOptions switch
            {
                BodySortCategory.Gravity => q.ThenBy(b => b.SurfaceGravity, dir),
                BodySortCategory.Distance => q.ThenBy(b => b.DistanceFromArrivalLs, dir),
                BodySortCategory.Type => q.ThenBy(b => b.PlanetClass, dir),
                BodySortCategory.Name => q.ThenBy(BodyNameSorting, dir),
                BodySortCategory.BodyId => q.ThenBy(b => b.BodyId, dir),
                BodySortCategory.BioSignals => q.ThenBy(b => b.BioSignalCount, dir),
                BodySortCategory.GeoSignals => q.ThenBy(b => b.GeoSignalCount, dir),
                BodySortCategory.MiningSignals => q.ThenBy(b => b.PlanetaryMiningSignalCount, dir),
                BodySortCategory.WorthMappingValue => q.ThenBy(WorthMapping, dir).ThenBy(BodyValue, dir),
                BodySortCategory.WorthMappingDistance => q.ThenBy(WorthMapping, dir).ThenBy(b => b.DistanceFromArrivalLs, reverse),
                BodySortCategory.WorthMappingBodyID => q.ThenBy(WorthMapping, dir).ThenBy(b => b.BodyId, reverse),
                BodySortCategory.None => q,
                _ => q.ThenBy(BodyValue, dir),
            };
        }

        // SystemBodyVM.Value
        private static ulong BodyValue(SystemBody b) =>
            b.MappedValue > 0 ? b.MappedValue : b.EstimatedValue > 0 ? b.EstimatedValue : 100;

        // SystemBodyVM.WorthMapping
        private bool WorthMapping(SystemBody b)
        {
            var view = settings.ExplorationViewSettings;
            return BodyStatus(b) == nameof(DiscoveryStatus.WorthMapping) && view.WorthMappingDistance == 0
                || b.DistanceFromArrivalLs <= view.WorthMappingDistance;
        }

        // SystemBodyVM.BodyNameSorting: numbers padded so "Body 10" sorts after "Body 9"
        private static readonly Regex NumberRegex = new(@"\d+", RegexOptions.Compiled);
        private static string BodyNameSorting(SystemBody b) =>
            string.IsNullOrEmpty(b.BodyNameLocal) ? string.Empty : NumberRegex.Replace(b.BodyNameLocal, m => m.Value.PadLeft(10, '0'));

        private ExplorationSystemDto ToDto(StarSystem s, DateTime cartoDate, DateTime exoDate, bool onlyUnsold)
        {
            var bodies = s.Bodies.Values
                .Where(b => !b.NonBody)
                .Where(b => !onlyUnsold || b.BodyDataState == DataState.Unsold || (b.OrganicScanItems?.Count ?? 0) > 0)
                // The current system always uses the user's sort settings, wherever it appears; other systems are in body ID order.
                .Pipe(x => s.Address == shared.CurrentSystem?.Address ? SortBodies(x) : x.OrderBy(b => b.BodyId))
                .Select(b => new BodyDto(b.BodyNameLocal, b.DistanceFromArrivalLs, (long)b.MappedValue,
                    b.BodyDataState.GetEnumDescription(), BodyKind(b), b.BioSignalCount, b.GeoSignalCount,
                    BioValueRange(b), BodyStatus(b), BodyWasMapped(b),
                    b.MinExoValue > settings.ExoViewSettings.ExoValuableBodyValue,
                    [.. (b.OrganicScanItems ?? []).Where(o => !o.IsHidden).OrderBy(o => o.GenusEnglish).ThenBy(o => o.SpeciesEnglish).Select(o => ToDto(o, b))]))
                .ToList();

            return new ExplorationSystemDto(s.Name, s.Address, s.UnsoldCount,
                (long)s.GetCommanderCartoValue(cartoDate), s.GetCommanderExoValue(exoDate), s.KnownToApi, bodies);
        }

        public ExplorationDto Exploration()
        {
            var cartoDate = settings.ExplorationViewSettings.IgnoredCartoDate;
            var exoDate = settings.ExoViewSettings.IgnoredExoDate;

            var current = shared.CurrentSystem;

            long cartoTotal = (long)shared.GetEstimatedBaseCartoValue() + (long)(current?.GetCommanderCartoValue(cartoDate) ?? 0);
            long exoTotal = shared.GetEstimatedBaseExoValue() + (current?.GetCommanderExoValue(exoDate) ?? 0);

            var unsold = shared.GetUnsoldCartoSystems().OrderBy(x => x.Name)
                               .Select(x => ToDto(x, cartoDate, exoDate, true)).ToList();

            return new ExplorationDto(cartoTotal, (long)(cartoTotal * MathsHelpers.CarrierRate), exoTotal,
                current is null ? null : ToDto(current, cartoDate, exoDate, false), unsold);
        }
    }

    internal static class WebSortExtensions
    {
        public static IOrderedEnumerable<T> ThenBy<T, TKey>(this IOrderedEnumerable<T> source, Func<T, TKey> key, ListSortDirection direction) =>
            direction == ListSortDirection.Descending ? source.ThenByDescending(key) : source.ThenBy(key);

        public static TResult Pipe<T, TResult>(this T source, Func<T, TResult> f) => f(source);
    }
}
