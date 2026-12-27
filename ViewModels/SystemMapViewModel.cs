using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.SystemMap;
using ODMVVM.SystemMap;
using System.Windows.Threading;

namespace ODEliteTracker.ViewModels
{
    /// <summary>The system map of where the user is, or of any system they search for.</summary>
    public sealed class SystemMapViewModel : SystemViewModelBase
    {
        private readonly SettingsStore settingsStore;
        private readonly DispatcherTimer distanceTimer;

        private SystemOrbits orbits = SystemOrbits.Empty;
        private bool isCalculating;

        public SystemMapViewModel(SharedDataStore sharedData, SettingsStore settingsStore, SpanshClient spanshClient, EdsmSystemSearch edsm, NotificationService notificationService)
            : base(sharedData, spanshClient, edsm, notificationService)
        {
            this.settingsStore = settingsStore;

            distanceTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
            distanceTimer.Tick += (_, _) => UpdateDistance();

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
        }

        protected override void OnBodiesChanged()
        {
            orbits = new(MapBodies);
            var lost = MapBodies.Count(x => (x.IsStar || x.IsPlanet) && orbits.Find(x.Id) is null);
            OrreryNote = lost == 0 ? string.Empty : Loc.Count(lost, $"{lost} body is not shown, as its orbit is not fully known", $"{lost} bodies are not shown, as their orbits are not fully known");
            var slots = MapBodies.Sum(x => x.SurfaceSlots);
            SurfaceSlots = ClosedSystems.Contains(SystemKey) ? Loc.Format($"{ClosedSystems.GetDescription(SystemKey)}, so nothing can be built here")
                : MapBodies.Count == 0 ? string.Empty : Loc.Format($"Surface build slots: {slots} (estimated)");
            UpdateDetails();
            UpdateCompare();
        }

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
            distanceTimer.Stop();
        }

        public override string ToString() => Loc.Get("System Map");
    }
}
