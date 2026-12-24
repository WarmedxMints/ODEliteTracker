using EliteJournalReader;
using ODEliteTracker.Database;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Exploration.Statistics;
using ODEliteTracker.Models.History;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Exploration.Statistics;
using ODEliteTracker.ViewModels.ModelViews.SystemMap;
using ODJournalDatabase.Database.DTOs;
using ODJournalDatabase.Database.Interfaces;
using ODMVVM.Commands;
using ODMVVM.Events;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Collections.Specialized;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;

namespace ODEliteTracker.ViewModels.ModelViews.Exploration
{
    public sealed record StatisticsRangeOption(string Name, StatisticsRange Value);

    /// <summary>What a commander has explored between two dates, read from the journal database.</summary>
    public sealed class ExplorationStatisticsContainer : ODObservableObject, ISharedInstance
    {
        private const string DateFormat = "dd MMM yyyy  HH:mm";
        // Nothing is older than the game
        private static readonly DateTime firstDay = new(2014, 12, 16, 0, 0, 0, DateTimeKind.Utc);
        // An event can be saved a while after it happened
        private static readonly TimeSpan saveDelay = TimeSpan.FromMinutes(10);
        private static readonly HashSet<JournalTypeEnum> eventTypes = [.. ExplorationStatisticsBuilder.EventTypes];
        private static readonly JournalTypeEnum[] arrivalTypes = [JournalTypeEnum.FSDJump, JournalTypeEnum.CarrierJump, JournalTypeEnum.Location];

        /// <summary>Changes all at once, so the grid keeps its sorting.</summary>
        private sealed class LocationList : List<StatisticLocation>, INotifyCollectionChanged
        {
            public event NotifyCollectionChangedEventHandler? CollectionChanged;

            public void Replace(IEnumerable<StatisticLocation> locations)
            {
                Clear();
                AddRange(locations);
                CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset));
            }
        }

        private readonly ODEliteTrackerDatabaseProvider database;
        private readonly SettingsStore settingsStore;
        private readonly HistoryStore historyStore;
        private readonly AppLogService appLog;
        private readonly DispatcherTimer reloadTimer;
        private readonly DispatcherTimer liveTimer;
        private readonly LocationList locations = [];
        private readonly List<HistoryEntry> waiting = [];
        private CancellationTokenSource loadCancellation = new();
        private ExplorationStatisticsBuilder? builder;
        private DateTime loadedFrom;
        private bool isBuilding;
        private bool disposed;

        public ExplorationStatisticsContainer(IODDatabaseProvider database,
                                              SettingsStore settingsStore,
                                              HistoryStore historyStore,
                                              NotificationService notificationService,
                                              AppLogService appLog)
        {
            this.database = (ODEliteTrackerDatabaseProvider)database;
            this.settingsStore = settingsStore;
            this.historyStore = historyStore;
            this.appLog = appLog;

            Planets = new("Planets", OnRowSelected, LocationFilter.Terraformable, LocationFilter.Mapped, LocationFilter.NotMapped, LocationFilter.FirstDiscovered, LocationFilter.FirstMapped);
            Stars = new("Stars", OnRowSelected, LocationFilter.FirstDiscovered);
            Biology = new("Biology", OnRowSelected, LocationFilter.FirstLogged);
            Systems = new("Systems", OnRowSelected, LocationFilter.FirstDiscovered, LocationFilter.FullyScanned);
            Notable = new("Notable", OnRowSelected);
            Records = new("Records", OnRowSelected);
            Codex = new("Codex", OnRowSelected);
            sections = [Planets, Stars, Biology, Systems, Notable, Records, Codex];

            LocationsView = new(locations) { Filter = x => x is StatisticLocation location && selectedFilter.IsMatch(location) };

            FromPicker = new(() => GetStart() is var start && start < firstDay ? firstDay : start, x => SetRange(x, Settings.To));
            ToPicker = new(() => Settings.To ?? DateTime.UtcNow, x => SetRange(GetStart(), x));

            // Wait for a pause, as the date picker goes to each day clicked on the way
            reloadTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
            reloadTimer.Tick += (_, _) => _ = ReloadAsync();
            // A system scan gives many events at once
            liveTimer = new() { Interval = TimeSpan.FromSeconds(1) };
            liveTimer.Tick += (_, _) => _ = AddWaitingAsync();

            RefreshCommand = new ODRelayCommand(_ => _ = ReloadAsync());
            CopySystemCommand = new ODRelayCommand<StatisticLocation>(x => notificationService.SetClipboard(x.SystemName));
            CopyBodyCommand = new ODRelayCommand<StatisticLocation>(x => notificationService.SetClipboard(x.Name));
            OpenSpanshCommand = new ODRelayCommand<StatisticLocation>(x => ODMVVM.Helpers.OperatingSystem.OpenSpanshSystem(x.SystemAddress));

            historyStore.EntryAdded.Subscribe(OnEntryAdded);
            historyStore.StoreLive.Subscribe(OnStoreLive);

            if (historyStore.IsLive)
                _ = ReloadAsync();
        }

        public void Dispose()
        {
            disposed = true;
            reloadTimer.Stop();
            liveTimer.Stop();
            loadCancellation.Cancel();
            historyStore.EntryAdded.Unsubscribe(OnEntryAdded);
            historyStore.StoreLive.Unsubscribe(OnStoreLive);
        }

        public bool SharedIsLive => historyStore.IsLive;
        public ODEventHandler<bool> SharedInstanceLive { get; } = new();

        private ExplorationStatisticsSettings Settings => settingsStore.ExplorationViewSettings.Statistics;
        public GridSize GridSize => Settings.GridSize;

        public ICommand RefreshCommand { get; }
        public ICommand CopySystemCommand { get; }
        public ICommand CopyBodyCommand { get; }
        public ICommand OpenSpanshCommand { get; }

        #region Range
        public IReadOnlyList<StatisticsRangeOption> RangeOptions { get; } =
        [
            new(Loc.Get("Today"), StatisticsRange.Today),
            new(Loc.Get("Last 7 Days"), StatisticsRange.LastWeek),
            new(Loc.Get("Last 30 Days"), StatisticsRange.LastMonth),
            new(Loc.Get("This Year"), StatisticsRange.ThisYear),
            new(Loc.Get("All Time"), StatisticsRange.AllTime),
            new(Loc.Get("Custom"), StatisticsRange.Custom),
        ];

        public GameDatePickerVM FromPicker { get; }
        public GameDatePickerVM ToPicker { get; }

        public StatisticsRange SelectedRange
        {
            get => Settings.Range;
            set
            {
                if (Settings.Range == value)
                    return;

                // Custom starts from what is on screen
                Settings.From = GetStart();
                Settings.To = null;
                Settings.Range = value;
                OnRangeChanged();
            }
        }

        public bool IsToNow
        {
            get => Settings.To is null;
            set
            {
                if (value != IsToNow)
                    SetRange(GetStart(), value ? null : DateTime.UtcNow);
            }
        }

        public string FromText => GetStart() <= firstDay ? Loc.Get("The Beginning") : GetStart().ToLocalTime().ToString(DateFormat);
        public string ToText => Settings.To?.ToLocalTime().ToString(DateFormat) ?? Loc.Get("Now");

        private DateTime GetStart()
        {
            var today = DateTime.Now.Date;
            return Settings.Range switch
            {
                StatisticsRange.Today => today.ToUniversalTime(),
                StatisticsRange.LastWeek => today.AddDays(-7).ToUniversalTime(),
                StatisticsRange.LastMonth => today.AddDays(-30).ToUniversalTime(),
                StatisticsRange.ThisYear => new DateTime(today.Year, 1, 1, 0, 0, 0, DateTimeKind.Local).ToUniversalTime(),
                StatisticsRange.AllTime => firstDay,
                _ => Settings.From
            };
        }

        private void SetRange(DateTime from, DateTime? to)
        {
            Settings.From = from;
            Settings.To = to;
            Settings.Range = StatisticsRange.Custom;
            OnRangeChanged();
        }

        private void OnRangeChanged()
        {
            OnPropertyChanged(nameof(SelectedRange));
            OnPropertyChanged(nameof(IsToNow));
            OnPropertyChanged(nameof(FromText));
            OnPropertyChanged(nameof(ToText));
            reloadTimer.Stop();
            reloadTimer.Start();
        }
        #endregion

        #region Results
        private readonly StatisticSectionVM[] sections;
        public StatisticSectionVM Planets { get; }
        public StatisticSectionVM Stars { get; }
        public StatisticSectionVM Biology { get; }
        public StatisticSectionVM Systems { get; }
        public StatisticSectionVM Notable { get; }
        public StatisticSectionVM Records { get; }
        public StatisticSectionVM Codex { get; }

        private IReadOnlyList<StatisticTile> tiles = [];
        public IReadOnlyList<StatisticTile> Tiles { get => tiles; private set => SetProperty(ref tiles, value); }

        private string status = string.Empty;
        public string Status { get => status; private set => SetProperty(ref status, value); }

        private StatisticRowVM? selectedRow;
        /// <summary>The line whose places are listed.</summary>
        public StatisticRowVM? SelectedRow { get => selectedRow; private set => SetProperty(ref selectedRow, value); }

        public ListCollectionView LocationsView { get; }

        private LocationFilter selectedFilter = LocationFilter.All;
        public LocationFilter SelectedFilter
        {
            get => selectedFilter;
            set
            {
                // The box gives null while its choices change
                if (value is null || !SetProperty(ref selectedFilter, value))
                    return;
                LocationsView.Refresh();
                UpdateLocationsText();
            }
        }

        private string locationsText = string.Empty;
        public string LocationsText { get => locationsText; private set => SetProperty(ref locationsText, value); }

        private string locationsTitle = Loc.Get("Locations");
        public string LocationsTitle { get => locationsTitle; private set => SetProperty(ref locationsTitle, value); }

        private void OnRowSelected(StatisticRowVM row)
        {
            foreach (var section in sections)
            {
                if (section != row.Section)
                    section.SelectedRow = null;
            }

            // Records have an order of their own, and only the lists of one breakdown are worth comparing
            if (SelectedRow?.Section != row.Section)
                LocationsView.SortDescriptions.Clear();

            SelectedRow = row;
            if (!row.Section.Filters.Contains(selectedFilter))
            {
                selectedFilter = LocationFilter.All;
                OnPropertyChanged(nameof(SelectedFilter));
            }
            ShowLocations();
        }

        private void ShowLocations()
        {
            var found = SelectedRow?.Row.Locations ?? [];
            LocationsTitle = SelectedRow is null ? Loc.Get("Locations") : Loc.Format($"Locations - {SelectedRow.Row.Name}");

            // Nothing to do for most live events, and this would lose the selected place
            if (!found.SequenceEqual(locations, LocationComparer.Instance))
                locations.Replace(found);
            UpdateLocationsText();
        }

        private void UpdateLocationsText()
        {
            LocationsText = SelectedRow is null
                ? Loc.Get("Select a line of any breakdown to list where they are")
                : Loc.Format($"{LocationsView.Count:N0} listed. Right click one to copy its name or open it on Spansh");
        }

        private sealed class LocationComparer : IEqualityComparer<StatisticLocation>
        {
            public static LocationComparer Instance { get; } = new();

            public bool Equals(StatisticLocation? x, StatisticLocation? y)
                => x is not null && y is not null && x.SystemAddress == y.SystemAddress && x.Name == y.Name && x.Detail == y.Detail && x.Time == y.Time
                && x.Value == y.Value && x.IsMapped == y.IsMapped && x.IsFirstMapped == y.IsFirstMapped && x.IsFullyScanned == y.IsFullyScanned && x.IsFirstDiscovered == y.IsFirstDiscovered;

            public int GetHashCode(StatisticLocation location) => location.Name.GetHashCode();
        }

        private void Show(ExplorationStatistics statistics)
        {
            Tiles = statistics.Tiles;
            Planets.Update(statistics.Planets);
            Stars.Update(statistics.Stars);
            Biology.Update(statistics.Biology);
            Systems.Update(statistics.Systems);
            Notable.Update(statistics.Notable);
            Records.Update(statistics.Records);
            Codex.Update(statistics.Codex);

            // Its line can go when the range changes
            if (SelectedRow is { } row && !row.Section.Rows.Contains(row))
            {
                row.Section.SelectedRow = null;
                SelectedRow = null;
            }
            if (SelectedRow is null && Planets.Rows.Count > 0)
                Planets.SelectedRow = Planets.Rows[0];
            else
                ShowLocations();
        }
        #endregion

        #region Loading
        private async Task ReloadAsync()
        {
            reloadTimer.Stop();
            if (disposed || !historyStore.IsLive)
                return;

            loadCancellation.Cancel();
            loadCancellation = new();
            var ct = loadCancellation.Token;
            builder = null;
            waiting.Clear();

            var from = GetStart();
            var to = Settings.To;
            // These move on with the day
            OnPropertyChanged(nameof(FromText));

            if (to <= from)
            {
                Status = Loc.Get("The start has to be before the end");
                return;
            }

            Status = Loc.Get("Loading...");
            var commanderId = settingsStore.SelectedCommanderID;
            var temperature = settingsStore.ExplorationViewSettings.TemperatureDisplay;
            var recent = (historyStore.GetLiveEntries().FirstOrDefault()?.TimeStamp ?? DateTime.UtcNow) - saveDelay;

            try
            {
                var (loaded, recentKeys) = await Task.Run(() => LoadAsync(commanderId, from, to ?? DateTime.MaxValue, recent, ct), ct);
                if (ct.IsCancellationRequested)
                    return;

                // The latest might not be saved yet. Any after this come from the event, as both are on the UI thread
                waiting.Clear();
                var live = historyStore.GetLiveEntries().Where(x => IsWanted(x, from, to) && !recentKeys.Contains(x.Key)).ToList();
                var statistics = await Task.Run(() =>
                {
                    live.ForEach(x => loaded.Add(ExplorationStatisticsBuilder.Read(x.EventType, x.Json)));
                    return loaded.Build(temperature);
                }, ct);
                if (ct.IsCancellationRequested)
                    return;

                loadedFrom = from;
                builder = loaded;
                Show(statistics);
                Status = string.Empty;
                if (waiting.Count > 0)
                    liveTimer.Start();
            }
            catch (Exception) when (ct.IsCancellationRequested)
            {
                // A newer load has replaced this one
            }
            catch (Exception ex)
            {
                appLog.Error("Exploration", "Failed to load the exploration statistics", ex);
                Status = Loc.Get("Could not load the statistics, see the app log");
            }
        }

        /// <returns>The events added up, and which of the recent ones were in the database.</returns>
        private async Task<(ExplorationStatisticsBuilder Builder, HashSet<(string, long)> RecentKeys)> LoadAsync(int commanderId, DateTime from, DateTime before, DateTime recent, CancellationToken ct)
        {
            var result = new ExplorationStatisticsBuilder();
            var recentKeys = new HashSet<(string, long)>();

            // The start can be part way through a system, and most events don't say where they were
            var arrival = await database.GetJournalPage(commanderId, arrivalTypes, DateTime.MinValue, from, 1, ct);
            if (arrival.Count > 0)
            {
                await foreach (var entry in database.GetJournalRange(commanderId, ExplorationStatisticsBuilder.EventTypes, arrival[0].TimeStamp, from, ct))
                    result.AddEarlier(Read(entry));
            }

            await foreach (var entry in database.GetJournalRange(commanderId, ExplorationStatisticsBuilder.EventTypes, from, before, ct))
            {
                result.Add(Read(entry));
                if (entry.TimeStamp >= recent)
                    recentKeys.Add((entry.Filename, entry.Offset));
            }
            return (result, recentKeys);

            static JournalEventArgs? Read(JournalEntryDTO entry) => ExplorationStatisticsBuilder.Read((JournalTypeEnum)entry.EventTypeId, entry.EventData);
        }
        #endregion

        #region Live
        private static bool IsWanted(HistoryEntry entry, DateTime from, DateTime? to)
            => eventTypes.Contains(entry.EventType) && entry.TimeStamp >= from && (to is null || entry.TimeStamp < to);

        private void OnStoreLive(object? sender, bool live)
        {
            if (live)
                _ = ReloadAsync();
        }

        private void OnEntryAdded(object? sender, HistoryEntry entry)
        {
            // While loading, builder is null and the load picks these up itself until it starts adding them up
            if (disposed || !historyStore.IsLive || !IsWanted(entry, builder is null ? GetStart() : loadedFrom, Settings.To))
                return;

            waiting.Add(entry);
            if (builder is not null && !isBuilding)
                liveTimer.Start();
        }

        private async Task AddWaitingAsync()
        {
            liveTimer.Stop();
            if (disposed || isBuilding || builder is not { } current || waiting.Count == 0)
                return;

            isBuilding = true;
            List<HistoryEntry> entries = [.. waiting];
            waiting.Clear();
            var temperature = settingsStore.ExplorationViewSettings.TemperatureDisplay;

            try
            {
                var statistics = await Task.Run(() =>
                {
                    entries.ForEach(x => current.Add(ExplorationStatisticsBuilder.Read(x.EventType, x.Json)));
                    return current.Build(temperature);
                });
                if (!disposed && current == builder)
                    Show(statistics);
            }
            catch (Exception ex)
            {
                appLog.Error("Exploration", "Failed to update the exploration statistics", ex);
            }
            finally
            {
                isBuilding = false;
                if (!disposed && waiting.Count > 0)
                    liveTimer.Start();
            }
        }
        #endregion
    }
}
