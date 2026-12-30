using NLog;
using ODEliteTracker.Database;
using ODEliteTracker.Database.DTOs;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODJournalDatabase.Database.Interfaces;
using ODMVVM.Colonisation;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace ODEliteTracker.ViewModels
{
    /// <summary>
    /// Finds the fewest colonies that link two systems. Space that hasn't been explored isn't on any website,
    /// so it collects the systems from the routes the user plots in the galaxy map.
    /// There is one for the whole app, so it goes on collecting while another view is open.
    /// </summary>
    public sealed class ColonyRouteFinderViewModel : ODObservableObject
    {
        /// <summary>A system further from the straight line than this is of no use to a short route.</summary>
        private const double CorridorRadius = 30;
        /// <summary>How much of the line to ask Spansh for at a time.</summary>
        private const double CorridorStep = 60;

        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        private readonly SharedDataStore sharedData;
        private readonly ColonisationStore colonisationStore;
        private readonly SpanshClient spanshClient;
        private readonly EdsmSystemSearch edsm;
        private readonly SettingsStore settings;
        private readonly ODEliteTrackerDatabaseProvider database;
        private List<(ulong Address, string Name, ODEliteTracker.Models.Galaxy.Position Position)>? visitedSystems;
        private readonly DispatcherTimer findTimer;

        private readonly Dictionary<ulong, RouteBucketSystemVM> bucket = [];
        private int commanderId;
        private int plots;
        /// <summary>The same route comes again when the app checks for one.</summary>
        private ulong[] lastPlot = [];
        private CancellationTokenSource? findToken;
        private CancellationTokenSource? searchToken;

        public ColonyRouteFinderViewModel(SharedDataStore sharedData, ColonisationStore colonisationStore, SpanshClient spanshClient, EdsmSystemSearch edsm, SettingsStore settings, NotificationService notification, IODDatabaseProvider database)
        {
            this.sharedData = sharedData;
            this.colonisationStore = colonisationStore;
            this.spanshClient = spanshClient;
            this.edsm = edsm;
            this.settings = settings;
            this.database = (ODEliteTrackerDatabaseProvider)database;

            // Several plots can come in quickly
            findTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
            findTimer.Tick += OnFindTimer;

            SetStartCommand = new ODRelayCommand(_ => _ = SetEndAsync(StartText, RouteBucketRole.Start), _ => StartText.Trim().Length > 0);
            SetTargetCommand = new ODRelayCommand(_ => _ = SetEndAsync(TargetText, RouteBucketRole.Target), _ => TargetText.Trim().Length > 0);
            UseLastPlotCommand = new ODRelayCommand(_ => UseLastPlot());
            SearchCorridorCommand = new ODRelayCommand(_ => _ = SearchCorridorAsync(), _ => HasEnds && !IsSearching);
            CopyNameCommand = new ODRelayCommand<string>(notification.SetClipboard, x => !string.IsNullOrEmpty(x));
            StartHereCommand = new ODRelayCommand<RouteBucketSystemVM>(x => SetEnd(x.System, RouteBucketRole.Start), x => x is not null);
            TargetHereCommand = new ODRelayCommand<RouteBucketSystemVM>(x => SetEnd(x.System, RouteBucketRole.Target), x => x is not null);
            RemoveCommand = new ODRelayCommand<RouteBucketSystemVM>(Remove, x => x is not null);

            sharedData.StoreLive += OnStoreLive;
            sharedData.CurrentRouteChanged += OnRoutePlotted;
            sharedData.CurrentSystemChanged += OnCurrentSystemChanged;

            if (sharedData.IsLive)
                Load();
        }

        #region Properties
        public ICommand SetStartCommand { get; }
        public ICommand SetTargetCommand { get; }
        public ICommand UseLastPlotCommand { get; }
        public ICommand SearchCorridorCommand { get; }
        public ICommand CopyNameCommand { get; }
        public ICommand StartHereCommand { get; }
        public ICommand TargetHereCommand { get; }
        public ICommand RemoveCommand { get; }

        private RouteBucketSystemVM? start;
        private RouteBucketSystemVM? target;
        public bool HasEnds => start is not null && target is not null;
        public bool HasTarget => target is not null;

        private string startText = string.Empty;
        public string StartText { get => startText; set => SetProperty(ref startText, value); }

        private string targetText = string.Empty;
        public string TargetText { get => targetText; set => SetProperty(ref targetText, value); }

        /// <summary>Adds the systems of every route that is plotted.</summary>
        public bool IsCollecting
        {
            get => settings.ColonisationSettings.CollectPlottedRoutes;
            set
            {
                if (settings.ColonisationSettings.CollectPlottedRoutes == value)
                    return;
                settings.ColonisationSettings.CollectPlottedRoutes = value;
                OnPropertyChanged();
            }
        }

        /// <summary>Every colony gets the faction of the station it was claimed from, so all of them have to begin from the same one.</summary>
        public bool IsFactionBridge
        {
            get => settings.ColonisationSettings.FactionBridge;
            set
            {
                if (settings.ColonisationSettings.FactionBridge == value)
                    return;
                settings.ColonisationSettings.FactionBridge = value;
                OnPropertyChanged();
                QueueFind();
            }
        }

        /// <summary>Uses systems that somebody else has claimed. The user's own always are.</summary>
        public bool UseUnfinished
        {
            get => settings.ColonisationSettings.UseUnfinishedColonies;
            set
            {
                if (settings.ColonisationSettings.UseUnfinishedColonies == value)
                    return;
                settings.ColonisationSettings.UseUnfinishedColonies = value;
                OnPropertyChanged();
                QueueFind();
            }
        }

        private IReadOnlyList<string> factions = [];
        /// <summary>Those with a station at the start.</summary>
        public IReadOnlyList<string> Factions { get => factions; private set => SetProperty(ref factions, value); }

        private string? faction;
        public string? Faction
        {
            get => faction;
            set
            {
                // The list sets it to nothing when it changes
                if (string.IsNullOrEmpty(value) || !SetProperty(ref faction, value))
                    return;
                settings.ColonisationSettings.BridgeFaction = value;
                QueueFind();
            }
        }

        private bool isSearching;
        public bool IsSearching
        {
            get => isSearching;
            private set
            {
                if (SetProperty(ref isSearching, value))
                    CommandManager.InvalidateRequerySuggested();
            }
        }

        private string status = string.Empty;
        public string Status { get => status; private set => SetProperty(ref status, value); }

        private string summary = string.Empty;
        public string Summary { get => summary; private set => SetProperty(ref summary, value); }

        private IReadOnlyList<RouteBucketSystemVM> systems = [];
        public IReadOnlyList<RouteBucketSystemVM> Systems { get => systems; private set => SetProperty(ref systems, value); }

        private IReadOnlyList<FoundRouteVM> routes = [];
        public IReadOnlyList<FoundRouteVM> Routes { get => routes; private set => SetProperty(ref routes, value); }

        private FoundRouteVM? selectedRoute;
        public FoundRouteVM? SelectedRoute { get => selectedRoute; set => SetProperty(ref selectedRoute, value); }

        private IReadOnlyList<RouteGapVM> gaps = [];
        public IReadOnlyList<RouteGapVM> Gaps { get => gaps; private set => SetProperty(ref gaps, value); }
        #endregion

        #region Bucket
        private void OnStoreLive(object? sender, bool live)
        {
            if (live)
                OnUi(Load);
        }

        private void Load()
        {
            commanderId = settings.SelectedCommanderID;
            searchToken?.Cancel();
            bucket.Clear();
            start = target = null;
            plots = 0;
            lastPlot = [];

            foreach (var system in database.GetRouteBucket(commanderId))
            {
                var vm = new RouteBucketSystemVM(system);
                bucket[system.SystemAddress] = vm;
                if (system.Role == RouteBucketRole.Start)
                    start = vm;
                if (system.Role == RouteBucketRole.Target)
                    target = vm;
            }
            Status = string.Empty;
            OnEndsChanged();
            QueueFind();
        }

        private void OnRoutePlotted(object? sender, List<StarSystem> route)
        {
            // The store clears its own list for the next one
            var copy = route.ToList();
            OnUi(() =>
            {
                if (IsCollecting && sharedData.IsLive && copy.Count > 1 && !copy.Select(x => x.Address).SequenceEqual(lastPlot))
                    AddPlot(copy);
            });
        }

        /// <summary>A colony on the way may have been finished since.</summary>
        private void OnCurrentSystemChanged(object? sender, StarSystem? system)
        {
            if (system is null)
                return;
            OnUi(() =>
            {
                if (sharedData.IsLive && bucket.TryGetValue(system.Address, out var known) && known.UpdateColony(system.ControllingFaction))
                    QueueFind();
            });
        }

        private void UseLastPlot()
        {
            var route = sharedData.GetNavRoute()?.Route;
            if (route is null || route.Count < 2)
            {
                Status = Loc.Get("There is no route plotted in the galaxy map");
                return;
            }

            var plotted = route.Select(x => new StarSystem(x)).ToList();
            SetEnd(ToSystem(plotted[0], RouteBucketSource.NavRoute), RouteBucketRole.Start, false);
            SetEnd(ToSystem(plotted[^1], RouteBucketSource.NavRoute), RouteBucketRole.Target, false);
            AddPlot(plotted);
        }

        private void AddPlot(List<StarSystem> route)
        {
            lastPlot = [.. route.Select(x => x.Address)];

            // The first plot says where the bridge goes
            if (start is null)
                SetEnd(ToSystem(route[0], RouteBucketSource.NavRoute), RouteBucketRole.Start, false);
            if (target is null && route[^1].Address != start!.System.SystemAddress)
                SetEnd(ToSystem(route[^1], RouteBucketSource.NavRoute), RouteBucketRole.Target, false);

            var near = route.Where(x => IsInCorridor(x.Position)).Select(x => ToSystem(x, RouteBucketSource.NavRoute)).ToList();
            var added = Add(near);
            plots++;
            Status = near.Count == 0
                ? Loc.Get("That plot was nowhere near the line, so nothing was added")
                : Loc.Format($"Plot {plots}: {added} new of {route.Count} systems");
            Save();
            QueueFind();
        }

        /// <returns>How many are new.</returns>
        private int Add(IEnumerable<RouteBucketSystemDTO> found)
        {
            var added = 0;
            foreach (var system in found)
            {
                if (bucket.TryGetValue(system.SystemAddress, out var known))
                {
                    Update(known.System, system);
                    continue;
                }
                bucket[system.SystemAddress] = new(system);
                added++;
            }
            return added;
        }

        private static void Update(RouteBucketSystemDTO known, RouteBucketSystemDTO found)
        {
            if (known == found)
                return;
            // Spansh doesn't give the star
            if (known.StarClass.Length == 0)
                known.StarClass = found.StarClass;

            // Not every player's data gets to both sites, so the one that is further along is right. Only Spansh has claims, and who sells them
            var isNews = found.Source switch
            {
                RouteBucketSource.Spansh => found.Colony >= known.Colony || known.Colony != RouteBucketColony.Colonised,
                RouteBucketSource.Edsm => found.Colony > known.Colony,
                _ => false,
            };
            if (!isNews)
                return;
            known.Colony = found.Colony;
            known.ControllingFaction = found.ControllingFaction;
            known.ClaimFactions = found.ClaimFactions;
        }

        private void Remove(RouteBucketSystemVM system)
        {
            bucket.Remove(system.System.SystemAddress);
            lastPlot = [];
            if (system == start)
                start = null;
            if (system == target)
                target = null;
            OnEndsChanged();
            Save();
            QueueFind();
        }

        /// <summary>Empties the bucket.</summary>
        /// <param name="next">For the next bridge, which starts where this one ends. Otherwise the start and the target stay.</param>
        public void Clear(bool next)
        {
            searchToken?.Cancel();
            var newStart = next ? target?.System : start?.System;
            var newTarget = next ? null : target?.System;
            bucket.Clear();
            start = target = null;
            plots = 0;
            lastPlot = [];
            if (newStart is not null)
                SetEnd(newStart, RouteBucketRole.Start, false);
            if (newTarget is not null)
                SetEnd(newTarget, RouteBucketRole.Target, false);
            OnEndsChanged();
            Status = next ? Loc.Get("Ready for the next bridge. Plot to its target, or type it in") : Loc.Get("Emptied");
            Save();
            QueueFind();
        }

        private void Save()
        {
            foreach (var system in bucket.Values)
                system.System.CommanderID = commanderId;
            try
            {
                database.SaveRouteBucket(commanderId, [.. bucket.Values.Select(x => x.System)]);
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Failed to save the route bucket");
                Status = Loc.Get("The systems could not be saved");
            }
        }

        private static RouteBucketSystemDTO ToSystem(StarSystem system, RouteBucketSource source)
        {
            return ToSystem(system.Address, system.Name, system.Position, source, system.StarType == EliteJournalReader.StarType.Unknown ? string.Empty : system.StarType.ToString());
        }

        private static RouteBucketSystemDTO ToSystem(ulong address, string name, Position position, RouteBucketSource source, string starClass)
        {
            // Without the rounding of the journal reader
            var star = new ColonyRouteStar(address, name, position.X, position.Y, position.Z);
            return new() { SystemAddress = address, SystemName = name, X = star.X, Y = star.Y, Z = star.Z, StarClass = starClass, Source = source };
        }

        private static RouteBucketSystemDTO ToSystem(SpanshSystemSearchResult found)
        {
            var system = ToSystem(found.Id64, found.Name, new(found.X, found.Y, found.Z), RouteBucketSource.Spansh, string.Empty);
            // One can be both, while more is being built there
            if (found.IsColonised == true || found.Population > 0)
            {
                system.Colony = RouteBucketColony.Colonised;
                system.ControllingFaction = found.ControllingFaction ?? string.Empty;
                system.ClaimFactions = string.Join('\n', (found.Stations ?? []).Where(x => x.SellsClaims && !string.IsNullOrEmpty(x.ControllingFaction)).Select(x => x.ControllingFaction).Distinct());
            }
            else if (found.IsBeingColonised == true)
            {
                system.Colony = RouteBucketColony.Unfinished;
            }
            return system;
        }

        private static RouteBucketSystemDTO ToSystem(EdsmSystem found)
        {
            var system = ToSystem(found.Id64, found.Name, found.Position, RouteBucketSource.Edsm, found.StarClass);
            if (found.ControllingFaction == RouteBucketSystemVM.ConstructionFaction)
            {
                system.Colony = RouteBucketColony.Unfinished;
            }
            else if (found.ControllingFaction.Length > 0 || found.Population > 0)
            {
                system.Colony = RouteBucketColony.Colonised;
                system.ControllingFaction = found.ControllingFaction;
            }
            return system;
        }

        private bool IsInCorridor(Position position)
        {
            return HasEnds && new ColonyRouteStar(0, string.Empty, position.X, position.Y, position.Z).DistanceToLine(start!.Star, target!.Star) <= CorridorRadius;
        }
        #endregion

        #region Start and target
        private async Task SetEndAsync(string text, RouteBucketRole role)
        {
            var name = text.Trim();
            bool IsMatch(string x) => string.Equals(x, name, StringComparison.OrdinalIgnoreCase);

            if (bucket.Values.FirstOrDefault(x => IsMatch(x.Name)) is { } inBucket)
            {
                SetEnd(inBucket.System, role);
                return;
            }
            if (sharedData.Systems.Values.FirstOrDefault(x => IsMatch(x.Name) && HasPosition(x)) is { } known)
            {
                SetEnd(ToSystem(known, RouteBucketSource.Journal), role);
                return;
            }

            var id = commanderId;
            Status = Loc.Format($"Looking for {name} on Spansh and EDSM");
            SpanshSystemSearchResult? found = null;
            try
            {
                found = await spanshClient.FindSystemByNameOrPrefixAsync(name);
            }
            catch (Exception ex)
            {
                logger.Warn(ex, "Spansh could not be asked for a system");
            }
            if (id != commanderId)
                return;
            if (found is null || !IsMatch(found.Name))
            {
                EdsmSystem? other = null;
                try
                {
                    other = await edsm.GetSystemAsync(name);
                }
                catch (Exception ex)
                {
                    logger.Warn(ex, "EDSM could not be asked for a system");
                }
                if (id != commanderId)
                    return;
                if (other is not null && IsMatch(other.Name))
                {
                    SetEnd(ToSystem(other), role);
                    return;
                }
                Status = Loc.Format($"{name} isn't known yet. Plot a route to it and it will be");
                return;
            }
            SetEnd(ToSystem(found), role);
        }

        private void SetEnd(RouteBucketSystemDTO system, RouteBucketRole role, bool find = true)
        {
            if (bucket.TryGetValue(system.SystemAddress, out var vm))
            {
                Update(vm.System, system);
            }
            else
            {
                bucket[system.SystemAddress] = vm = new(system);
            }

            if (role == RouteBucketRole.Start)
            {
                if (start is not null)
                    start.System.Role = RouteBucketRole.None;
                start = vm;
                if (target == vm)
                    target = null;
            }
            else
            {
                if (target is not null)
                    target.System.Role = RouteBucketRole.None;
                target = vm;
                if (start == vm)
                    start = null;
            }
            vm.System.Role = role;
            OnEndsChanged();

            if (!find)
                return;
            // The same plot can add different systems now
            lastPlot = [];
            Status = string.Empty;
            Save();
            QueueFind();
        }

        private void OnEndsChanged()
        {
            StartText = start?.Name ?? string.Empty;
            TargetText = target?.Name ?? string.Empty;
            OnPropertyChanged(nameof(HasEnds));
            OnPropertyChanged(nameof(HasTarget));
            CommandManager.InvalidateRequerySuggested();
        }
        #endregion

        #region Corridor
        /// <summary>A system can be known from a jump target alone, which only has an approximate position.</summary>
        private static bool HasPosition(StarSystem system)
        {
            return system.Source != StarSystemSource.FSDTarget && system.Position is { } position && (position.X != 0 || position.Y != 0 || position.Z != 0 || system.Name == "Sol");
        }

        private async Task SearchCorridorAsync()
        {
            if (start is null || target is null)
                return;

            using var source = new CancellationTokenSource();
            searchToken = source;
            var token = source.Token;
            IsSearching = true;
            try
            {
                var added = Add(sharedData.Systems.Values.Where(x => HasPosition(x) && IsInCorridor(x.Position)).Select(x => ToSystem(x, RouteBucketSource.Journal)).ToList());

                // Every system you have ever visited, read from the journals once and kept for the session.
                visitedSystems ??= await database.GetVisitedSystemsAsync();
                added += Add(visitedSystems.Where(x => IsInCorridor(x.Position)).Select(x => ToSystem(x.Address, x.Name, x.Position, RouteBucketSource.Journal, string.Empty)));

                ColonyRouteStar a = start.Star, b = target.Star;
                var edsmFailed = false;
                var steps = Math.Max(1, (int)Math.Ceiling(a.DistanceTo(b) / CorridorStep));
                for (var i = 0; i < steps; i++)
                {
                    Status = Loc.Format($"Asking Spansh and EDSM for systems along the line, {i + 1} of {steps}");
                    var (from, to) = (GetPoint(a, b, (double)i / steps), GetPoint(a, b, (i + 1d) / steps));
                    Position min = new(Math.Min(from.X, to.X) - CorridorRadius, Math.Min(from.Y, to.Y) - CorridorRadius, Math.Min(from.Z, to.Z) - CorridorRadius);
                    Position max = new(Math.Max(from.X, to.X) + CorridorRadius, Math.Max(from.Y, to.Y) + CorridorRadius, Math.Max(from.Z, to.Z) + CorridorRadius);
                    var fromEdsm = edsmFailed ? Task.FromResult<List<EdsmSystem>?>(null) : GetFromEdsmAsync(min, max, token);
                    var found = await spanshClient.GetSystemsInBoxelAsync(min, max, token);
                    var others = await fromEdsm;
                    edsmFailed |= others is null;

                    if (token.IsCancellationRequested)
                        return;
                    added += Add(found.Where(x => IsInCorridor(new(x.X, x.Y, x.Z))).Select(ToSystem));
                    added += Add((others ?? []).Where(x => IsInCorridor(x.Position)).Select(ToSystem));
                }
                foreach (var system in bucket.Values)
                    UpdateColony(system);
                var colonies = bucket.Values.Count(x => x.Colony == RouteBucketColony.Colonised);
                Status = Loc.Count(added, $"{added} new system from your journals, Spansh and EDSM, {colonies} colonised in all", $"{added} new systems from your journals, Spansh and EDSM, {colonies} colonised in all");
                if (edsmFailed)
                    Status += Loc.Get(". EDSM didn't answer");
                Save();
                QueueFind();
            }
            catch (Exception ex)
            {
                logger.Warn(ex, "Corridor search failed");
                Status = Loc.Get("The corridor could not be searched");
            }
            finally
            {
                if (searchToken == source)
                    searchToken = null;
                IsSearching = false;
            }
        }

        /// <returns>Nothing when it can't be reached.</returns>
        private async Task<List<EdsmSystem>?> GetFromEdsmAsync(Position min, Position max, CancellationToken token)
        {
            try
            {
                return await edsm.GetSystemsAsync(min, max, token);
            }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested)
                    logger.Warn(ex, "EDSM could not be searched");
                return null;
            }
        }

        private static Position GetPoint(ColonyRouteStar a, ColonyRouteStar b, double along) => new(a.X + (b.X - a.X) * along, a.Y + (b.Y - a.Y) * along, a.Z + (b.Z - a.Z) * along);
        #endregion

        #region Routes
        private void QueueFind()
        {
            findToken?.Cancel();
            findTimer.Stop();
            findTimer.Start();
        }

        private async void OnFindTimer(object? sender, EventArgs e)
        {
            findTimer.Stop();
            await FindAsync();
        }

        private async Task FindAsync()
        {
            foreach (var system in bucket.Values)
            {
                system.FromLine = HasEnds ? system.Star.DistanceToLine(start!.Star, target!.Star) : 0;
                system.FromStart = start is null ? 0 : system.Star.DistanceTo(start.Star);
                UpdateColony(system);
            }
            UpdateFactions();
            var colonies = SetLeftOut();
            Systems = [.. bucket.Values.OrderBy(x => x.FromStart)];

            if (start is null || target is null)
            {
                Routes = [];
                Gaps = [];
                SelectedRoute = null;
                Summary = start is null ? Loc.Get("Plot a route in the galaxy map to begin, or type in a start and a target") : Loc.Get("Plot to the target, or type it in");
                return;
            }

            ColonyRouteStar a = start.Star, b = target.Star;
            var stars = bucket.Values.Where(x => !x.IsLeftOut).Select(x => x.Star).ToList();
            using var source = new CancellationTokenSource();
            findToken = source;
            try
            {
                var result = await Task.Run(() => ColonyRouteFinder.Find(stars, a, b, colonies, token: source.Token), source.Token);
                if (!source.IsCancellationRequested)
                    Show(result, a, b);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                logger.Error(ex, "Failed to find a colony route");
                Status = Loc.Get("Something went wrong while looking for a route");
            }
            finally
            {
                if (findToken == source)
                    findToken = null;
            }
        }

        private void UpdateColony(RouteBucketSystemVM system)
        {
            system.UpdateColony(sharedData.Systems.GetValueOrDefault(system.System.SystemAddress)?.ControllingFaction);
        }

        private void UpdateFactions()
        {
            IReadOnlyList<string> found = start is null ? [] : [.. start.ClaimFactions.Order()];
            if (!found.SequenceEqual(Factions))
                Factions = found;

            // The one that was picked, or else the one in control
            var wanted = settings.ColonisationSettings.BridgeFaction;
            if (!found.Contains(wanted))
                wanted = found.Contains(start?.ControllingFaction ?? string.Empty) ? start!.ControllingFaction : found.FirstOrDefault();
            faction = wanted;
            OnPropertyChanged(nameof(Faction));
        }

        /// <summary>A system that is colonised can't be claimed again, so a route can only begin there.</summary>
        /// <returns>Those a route can begin from.</returns>
        private HashSet<ulong> SetLeftOut()
        {
            var ret = new HashSet<ulong>();
            var own = colonisationStore.CommanderSystems.Select(x => x.SystemAddress).ToHashSet();
            foreach (var system in bucket.Values)
            {
                var address = system.System.SystemAddress;
                var canStart = system.Colony == RouteBucketColony.Colonised && (!IsFactionBridge || faction is not null && system.ClaimFactions.Contains(faction));
                if (canStart)
                    ret.Add(address);

                system.IsLeftOut = system != start && system != target && system.Colony switch
                {
                    RouteBucketColony.Colonised => !canStart,
                    RouteBucketColony.Unfinished => !UseUnfinished && !own.Contains(address),
                    _ => system.ClosedText.Length > 0,
                };
            }
            return ret;
        }

        private void Show(ColonyRouteResult result, ColonyRouteStar a, ColonyRouteStar b)
        {
            Routes = [.. result.Routes.Select((x, i) => new FoundRouteVM(x, Loc.Format($"Route {i + 1}"), CreateHops(x)))];
            SelectedRoute = Routes.FirstOrDefault();
            Gaps = [.. result.Gaps.Select(x => new RouteGapVM(x))];

            var fewest = ColonyRouteFinder.GetFewestHops(a, b);
            var text = Loc.Format($"{a.DistanceTo(b):N2} ly in a straight line, so {fewest} hops at the very least. ");
            if (result.Routes.Count > 0)
                text += result.Routes[0].Stars[0].Address == a.Address
                    ? Loc.Format($"The best so far is {result.Routes[0].Hops}.")
                    : Loc.Format($"From {result.Routes[0].Stars[0].Name}, which is colonised, it only takes {result.Routes[0].Hops}.");
            else if (result.Break is { } gap)
                text += Loc.Format($"No route yet: nothing closes the {gap.Distance:N2} ly from {gap.From.Name} to {gap.To.Name}.");
            var unfinished = bucket.Values.Count(x => x.IsLeftOut && x.Colony == RouteBucketColony.Unfinished);
            if (unfinished > 0)
                text += " " + Loc.Count(unfinished, $"{unfinished} unfinished colony is left out.", $"{unfinished} unfinished colonies are left out.");
            if (target is { Colony: RouteBucketColony.None, ClosedText.Length: > 0 })
                text = Loc.Format($"{target.Name} can't be colonised: {target.ClosedText.ToLowerInvariant()}. {text}");
            Summary = text;
        }

        private List<FoundRouteHopVM> CreateHops(ColonyRoute route)
        {
            var end = route.Stars[^1];
            return [.. route.Stars.Select((x, i) => new FoundRouteHopVM(
                i,
                x.Address,
                x.Name,
                bucket.GetValueOrDefault(x.Address)?.StarClass ?? string.Empty,
                bucket.GetValueOrDefault(x.Address)?.ColonyText ?? string.Empty,
                i == 0 ? 0 : x.DistanceTo(route.Stars[i - 1]),
                x.DistanceTo(end)))];
        }
        #endregion

        private static void OnUi(Action action)
        {
            if (Application.Current?.Dispatcher is not { } dispatcher || dispatcher.CheckAccess())
                action();
            else
                dispatcher.BeginInvoke(action);
        }
    }
}
