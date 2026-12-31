using ODEliteTracker.Extensions;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.SystemMap;
using ODJournalDatabase.Database.Interfaces;
using ODMVVM.SystemMap;
using System.Collections.ObjectModel;
using System.Windows.Threading;

namespace ODEliteTracker.ViewModels
{
    /// <summary>The system map of where the user is, or of any system they search for.</summary>
    public sealed class SystemMapViewModel : SystemViewModelBase
    {
        private readonly SharedDataStore sharedData;
        private readonly SettingsStore settingsStore;
        private readonly DispatcherTimer distanceTimer;
        private readonly DispatcherTimer routeTimer;
        private readonly DispatcherTimer collisionTimer;

        private SystemOrbits orbits = SystemOrbits.Empty;
        private bool isCalculating;

        public SystemMapViewModel(SharedDataStore sharedData, SettingsStore settingsStore, SpanshClient spanshClient, EdsmSystemSearch edsm, NotificationService notificationService, IODDatabaseProvider databaseProvider)
            : base(sharedData, spanshClient, edsm, notificationService, databaseProvider)
        {
            this.sharedData = sharedData;
            this.settingsStore = settingsStore;

            distanceTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
            distanceTimer.Tick += (_, _) => UpdateDistance();

            // Everything is on the move, though not quickly enough to matter for a while
            routeTimer = new() { Interval = TimeSpan.FromMinutes(3) };
            routeTimer.Tick += (_, _) => UpdateSummary();
            if (PlanRoute)
                routeTimer.Start();

            collisionTimer = new() { Interval = TimeSpan.FromSeconds(10) };
            collisionTimer.Tick += (_, _) => UpdateCollisions();

            sharedData.CurrentBody_StationChanged += OnCurrentBodyChanged;
            sharedData.CartoDataSold += OnSummaryChanged;
            sharedData.OnBioDataSold += OnSummaryChanged;
            settingsStore.ShowBaseExoValuesChanged += OnSummaryChanged;
            sharedData.OnBioDataUpdated += OnBioDataUpdated;
            Start();
        }

        #region Properties
        public GridSize GridSize => settingsStore.SystemMapSettings.GridSize;

        public OrreryTimeVM OrreryTime { get; } = new();

        public bool ShowOrrery
        {
            get => settingsStore.SystemMapSettings.ShowOrrery;
            set
            {
                if (settingsStore.SystemMapSettings.ShowOrrery == value)
                    return;

                settingsStore.SystemMapSettings.ShowOrrery = value;
                // It stops while out of sight, so real time would have fallen behind
                if (value && OrreryTime.IsLive)
                    OrreryTime.GoToNow();
                OnPropertyChanged();
                OnPropertyChanged(nameof(ShowMap));
                UpdateDistance();
            }
        }

        public bool ShowMap { get => !ShowOrrery; set => ShowOrrery = !value; }

        private string orreryNote = string.Empty;
        public string OrreryNote { get => orreryNote; private set => SetProperty(ref orreryNote, value); }

        public bool ShowNames
        {
            get => settingsStore.SystemMapSettings.ShowNames;
            set
            {
                settingsStore.SystemMapSettings.ShowNames = value;
                OnPropertyChanged();
            }
        }

        public bool AutoFit
        {
            get => settingsStore.SystemMapSettings.AutoFit;
            set
            {
                settingsStore.SystemMapSettings.AutoFit = value;
                OnPropertyChanged();
            }
        }

        public bool ShowDistanceRings
        {
            get => settingsStore.SystemMapSettings.ShowDistanceRings;
            set
            {
                settingsStore.SystemMapSettings.ShowDistanceRings = value;
                OnPropertyChanged();
            }
        }

        public bool ShowDetails
        {
            get => settingsStore.SystemMapSettings.ShowDetails;
            set
            {
                settingsStore.SystemMapSettings.ShowDetails = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HideDetails));
            }
        }

        public bool HideDetails => !ShowDetails;

        private IReadOnlyList<MapSummaryItem> summary = [];
        /// <summary>What there is left to do in the system.</summary>
        public IReadOnlyList<MapSummaryItem> Summary { get => summary; private set => SetProperty(ref summary, value); }

        /// <summary>The bodies there is something left to do at.</summary>
        public ObservableCollection<MapWorthwhileBody> Worthwhile { get; } = [];

        public bool NothingWorthwhile => Worthwhile.Count == 0;

        public MapWorthwhileBody? SelectedWorthwhile
        {
            get => Worthwhile.FirstOrDefault(x => x.Id == SelectedBodyId);
            set
            {
                // Null when the list is being replaced
                if (value is not null)
                    SelectedBodyId = value.Id;
            }
        }

        /// <summary>Off, they are in order of distance from the main star.</summary>
        public bool PlanRoute
        {
            get => settingsStore.SystemMapSettings.PlanRoute;
            set
            {
                settingsStore.SystemMapSettings.PlanRoute = value;
                OnPropertyChanged();
                UpdateSummary();
                if (value)
                    routeTimer.Start();
                else
                    routeTimer.Stop();
            }
        }

        private IReadOnlyList<int> route = [];
        /// <summary>The bodies to fly between, starting with where the user is.</summary>
        public IReadOnlyList<int> Route { get => route; private set => SetProperty(ref route, value); }

        private IReadOnlyList<int> flownRoute = [];
        /// <summary>Where the user has been since jumping in, starting with the main star.</summary>
        public IReadOnlyList<int> FlownRoute { get => flownRoute; private set => SetProperty(ref flownRoute, value); }

        private string routeTotal = string.Empty;
        public string RouteTotal { get => routeTotal; private set => SetProperty(ref routeTotal, value); }

        public int SelectedTab
        {
            // The collisions tab is hidden without any
            get => settingsStore.SystemMapSettings.SelectedTab is var tab && tab == CollisionsTab && !HasCollisions ? 0 : tab;
            set
            {
                settingsStore.SystemMapSettings.SelectedTab = value;
                OnPropertyChanged();
            }
        }

        private string surfaceSlots = string.Empty;
        public string SurfaceSlots { get => surfaceSlots; private set => SetProperty(ref surfaceSlots, value); }

        private int? selectedBodyId;
        public int? SelectedBodyId
        {
            get => selectedBodyId;
            set
            {
                if (!SetProperty(ref selectedBodyId, value))
                    return;

                if (value == CompareBodyId)
                    compareBodyId = null;
                OnPropertyChanged(nameof(SelectedWorthwhile));
                UpdateDetails();
                UpdateCompare();
            }
        }

        private int? compareBodyId;
        /// <summary>The body to give the distance to.</summary>
        public int? CompareBodyId
        {
            get => compareBodyId;
            set
            {
                if (value == SelectedBodyId)
                    value = null;
                if (compareBodyId == value)
                    return;

                compareBodyId = value;
                UpdateCompare();
            }
        }

        private IReadOnlyList<MapBodyChoice> compareChoices = [];
        public IReadOnlyList<MapBodyChoice> CompareChoices { get => compareChoices; private set => SetProperty(ref compareChoices, value); }

        public MapBodyChoice? SelectedCompare
        {
            get => CompareChoices.FirstOrDefault(x => x.Id == CompareBodyId);
            set
            {
                // Null when the list is being replaced
                if (value is not null)
                    CompareBodyId = value.Id;
            }
        }

        private MapDistanceVM? distance;
        public MapDistanceVM? Distance { get => distance; private set => SetProperty(ref distance, value); }

        private MapBodyDetailsVM? details;
        public MapBodyDetailsVM? Details { get => details; private set => SetProperty(ref details, value); }
        #endregion

        protected override void OnSystemChanged()
        {
            compareBodyId = null;
            SelectedBodyId = null;
            SetCollisions([]);
        }

        protected override void OnBodiesChanged()
        {
            orbits = new(MapBodies);
            _ = FindCollisionsAsync();
            var lost = MapBodies.Count(x => (x.IsStar || x.IsPlanet) && orbits.Find(x.Id) is null);
            OrreryNote = lost == 0 ? string.Empty : Loc.Count(lost, $"{lost} body is not shown, as its orbit is not fully known", $"{lost} bodies are not shown, as their orbits are not fully known");
            var slots = MapBodies.Sum(x => x.SurfaceSlots);
            SurfaceSlots = ClosedSystems.Contains(SystemKey) ? Loc.Format($"{ClosedSystems.GetDescription(SystemKey)}, so nothing can be built here")
                : MapBodies.Count == 0 ? string.Empty : Loc.Format($"Surface build slots: {slots} (estimated)");
            UpdateSummary();
            UpdateDetails();
            UpdateCompare();
        }

        #region Summary
        // These can come from the thread reading the journal
        private void OnSummaryChanged(object? sender, EventArgs e) => OnUi(UpdateSummary);
        private void OnBioDataUpdated(object? sender, OrganicScanItem e) => OnUi(UpdateSummary);
        private void OnCurrentBodyChanged(object? sender, string? e)
        {
            if (PlanRoute)
                OnUi(UpdateSummary);
        }

        private void UpdateSummary()
        {
            if (IsDisposed)
                return;

            var isCurrent = SystemKey == sharedData.CurrentSystem?.Address;
            var found = MapSystemSummary.GetWorthwhile(Bodies, settingsStore.ExplorationViewSettings, settingsStore.ExoViewSettings.ShowBaseValues);
            var items = MapSystemSummary.Create(CurrentSystem, Bodies, found, isCurrent, settingsStore.ExplorationViewSettings);

            var visited = isCurrent ? sharedData.GetVisitedBodies(SystemKey) : [];
            var planned = PlanRoute ? MapRoute.Create(found, orbits, visited.Count > 0 ? visited[^1] : null, SystemName, DateTime.UtcNow) : new(found, [], string.Empty);
            if (!planned.Bodies.SequenceEqual(Worthwhile))
            {
                Worthwhile.MatchTo(planned.Bodies, x => x, x => x, x => x);
                OnPropertyChanged(nameof(NothingWorthwhile));
                OnPropertyChanged(nameof(SelectedWorthwhile));
            }
            if (!planned.Stops.SequenceEqual(Route))
                Route = planned.Stops;
            RouteTotal = planned.Total;

            IReadOnlyList<int> flown = PlanRoute && visited.Count > 0 && orbits.FindMainStar() is { } star ? [star.Body.Id, .. visited] : [];
            if (!flown.SequenceEqual(FlownRoute))
                FlownRoute = flown;

            // Another list with the same in it would close a tooltip being read
            if (!items.SequenceEqual(Summary))
                Summary = items;
        }
        #endregion

        #region Collisions
        private const int CollisionsTab = 2;
        private const int MostCollisions = 20;
        private CancellationTokenSource? collisionSearch;

        /// <summary>Bodies that pass through each other in the next year, soonest first.</summary>
        public IReadOnlyList<MapCollisionVM> Collisions { get; private set; } = [];
        /// <summary>For the orrery.</summary>
        public IReadOnlyList<BodyCollision> CollidingBodies { get; private set; } = [];
        public bool HasCollisions => Collisions.Count > 0;

        private string nextCollision = string.Empty;
        public string NextCollision { get => nextCollision; private set => SetProperty(ref nextCollision, value); }

        private async Task FindCollisionsAsync()
        {
            collisionSearch?.Cancel();
            var search = collisionSearch = new();
            var current = orbits;

            try
            {
                var found = await Task.Run(() => BodyCollisions.Find(current, DateTime.UtcNow, TimeSpan.FromDays(365), 3, search.Token), search.Token);

                // Another body or system could have come in since
                if (!search.IsCancellationRequested && !IsDisposed)
                    SetCollisions(found);
            }
            catch (OperationCanceledException) { }
        }

        private void SetCollisions(IReadOnlyList<BodyCollision> found)
        {
            CollidingBodies = found;
            OnPropertyChanged(nameof(CollidingBodies));

            var next = found.Take(MostCollisions).ToList();
            // Another list with the same in it would scroll back to the top
            if (next.Count != Collisions.Count || next.Zip(Collisions).Any(x => !x.Second.IsSame(x.First) || x.Second.CanShow != CanShow(x.First)))
            {
                var now = DateTime.UtcNow;
                Collisions = [.. next.Select(x => new MapCollisionVM(x, SystemName, CanShow(x), now))];
                OnPropertyChanged(nameof(Collisions));
                OnPropertyChanged(nameof(HasCollisions));
                OnPropertyChanged(nameof(SelectedTab));
            }

            UpdateCollisions();
        }

        private bool CanShow(BodyCollision collision) => orbits.Find(collision.First.Id) is not null && orbits.Find(collision.Second.Id) is not null;

        private void UpdateCollisions()
        {
            collisionTimer.IsEnabled = HasCollisions && !IsDisposed;

            var now = DateTime.UtcNow;
            foreach (var collision in Collisions)
                collision.Update(now);

            var next = Collisions.FirstOrDefault(x => !x.IsOver(now));
            NextCollision = next is null ? string.Empty
                : next.IsNow ? Loc.Format($"Colliding now: {next.Bodies}")
                : Loc.Format($"Next collision: {next.Bodies}, {next.Wait}");

            if (Collisions.Any(x => x.IsOver(now)))
                _ = FindCollisionsAsync();
        }

        /// <summary>Shows them in the orrery when they are closest together.</summary>
        public void ShowCollision(MapCollisionVM collision)
        {
            ShowOrrery = true;
            OrreryTime.GoTo(collision.Collision.Closest);
            SelectedBodyId = collision.Collision.First.Id;
            CompareBodyId = collision.Collision.Second.Id;
        }
        #endregion

        #region Details
        private void UpdateDetails()
        {
            Details = CreateDetails();
        }

        #region Distance
        private DateTime ShownTime => ShowOrrery ? OrreryTime.Time : DateTime.UtcNow;

        private void UpdateCompare()
        {
            var first = SelectedBodyId is { } id ? orbits.Find(id) : null;
            var second = CompareBodyId is { } otherId ? orbits.Find(otherId) : null;

            CompareChoices = first is null
                ? []
                : [new(null, Loc.Get("None")), .. MapBodies.Where(x => (x.IsStar || x.IsPlanet) && x.Id != first.Body.Id && orbits.Find(x.Id) is not null)
                                                  .Select(x => new MapBodyChoice(x.Id, x.Name.Length > 0 ? x.Name : SystemName))];
            OnPropertyChanged(nameof(CompareBodyId));
            OnPropertyChanged(nameof(SelectedCompare));

            if (first is null || second is null)
            {
                Distance = null;
                distanceTimer.Stop();
                return;
            }

            Distance = new(first, second);
            UpdateDistance();
            distanceTimer.Start();
        }

        private void UpdateDistance()
        {
            if (Distance is not { } current)
                return;

            var time = ShownTime;
            current.Update(time);
            if (!isCalculating && !current.IsCurrent(time))
                _ = CalculateDistanceAsync(current, time);
        }

        private async Task CalculateDistanceAsync(MapDistanceVM current, DateTime time)
        {
            isCalculating = true;
            try
            {
                var result = await Task.Run(() => current.Calculate(time));
                current.SetDistance(result, time);
            }
            finally
            {
                isCalculating = false;
            }

            // The user can have picked another while this one was being worked out
            if (!IsDisposed && current != Distance)
                UpdateDistance();
        }
        #endregion

        private MapBodyDetailsVM? CreateDetails()
        {
            if (SelectedBodyId is not { } id)
                return null;

            var units = settingsStore.ExplorationViewSettings;

            if (Bodies.FirstOrDefault(x => x.BodyId == id) is { } body && MapBodies.FirstOrDefault(x => x.Id == id) is { } mapBody)
                return new(body, mapBody, units);

            foreach (var star in Bodies.Where(x => x.IsStar))
            {
                for (var i = 0; i < star.Rings?.Count; i++)
                {
                    if (SystemMapHelper.GetBeltId(star.BodyId, i) == id)
                        return new(star, i, units);
                }
            }
            return null;
        }
        #endregion

        public override void Dispose()
        {
            base.Dispose();
            routeTimer.Stop();
            sharedData.CurrentBody_StationChanged -= OnCurrentBodyChanged;
            sharedData.CartoDataSold -= OnSummaryChanged;
            sharedData.OnBioDataSold -= OnSummaryChanged;
            settingsStore.ShowBaseExoValuesChanged -= OnSummaryChanged;
            sharedData.OnBioDataUpdated -= OnBioDataUpdated;
            distanceTimer.Stop();
            collisionTimer.Stop();
            collisionSearch?.Cancel();
        }

        public override string ToString() => Loc.Get("System Map");
    }
}
