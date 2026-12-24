using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.History;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews;
using ODEliteTracker.ViewModels.ModelViews.History;
using ODJournalDatabase.Database.Interfaces;
using ODMVVM.Commands;
using ODMVVM.SharedInstance;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;

namespace ODEliteTracker.ViewModels
{
    public sealed record HistoryTimeOption(string Name, HistoryTimeSpan Value);

    public sealed class HistoryViewModel : ODViewModel
    {
        private const int PageSize = 200;
        // A search usually matches few rows, so look through more each time
        private const int SearchPageSize = 1000;

        private readonly InstanceLease<AppLogContainer> appLogLease;
        private readonly HistoryStore historyStore;
        private readonly SettingsStore settingsStore;
        private readonly IODDatabaseProvider database;
        private readonly AppLogService appLog;

        private readonly HashSet<(string Filename, long Offset)> loadedKeys = [];
        private readonly DispatcherTimer searchTimer;
        private readonly DispatcherTimer filterTimer;
        private ObservableCollection<HistoryEntry> entries = [];
        private CancellationTokenSource loadCancellation = new();
        private DateTime oldestLoaded = DateTime.MaxValue;
        private bool reloading;
        private bool disposed;

        public HistoryViewModel(ISharedInstancePool sharedInstancePool,
                                HistoryStore historyStore,
                                SettingsStore settingsStore,
                                IODDatabaseProvider database,
                                NotificationService notificationService,
                                NotificationHistoryService notificationHistory,
                                AppLogService appLog)
        {
            appLogLease = sharedInstancePool.Acquire<AppLogContainer>();
            this.historyStore = historyStore;
            this.settingsStore = settingsStore;
            this.database = database;
            this.appLog = appLog;

            Notifications = new(notificationHistory);
            EventFilter = new(settingsStore.HistoryViewSettings.HiddenEvents);
            EventFilter.Changed += OnEventFilterChanged;
            entriesView = CreateView();

            searchTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
            searchTimer.Tick += OnSearchTimer;
            // Wait for a pause, as the user will often tick several events in a row
            filterTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
            filterTimer.Tick += OnFilterTimer;

            LoadOlderCommand = new ODRelayCommand(_ => _ = LoadOlderAsync(), _ => CanLoadOlder);
            CopySummaryCommand = new ODRelayCommand<HistoryEntry>(x => Copy(x.ToString()));
            CopyJsonCommand = new ODRelayCommand<HistoryEntry>(x => Copy(FormatJson(x.Json)));
            CopySystemCommand = new ODRelayCommand<HistoryEntry>(x => notificationService.SetClipboard(x.SystemName));

            this.historyStore.EntryAdded += OnEntryAdded;
            this.historyStore.StoreLive += OnStoreLive;

            if (this.historyStore.IsLive)
                _ = ReloadAsync();
        }

        public override bool IsLive => historyStore.IsLive;

        public AppLogContainer AppLog => appLogLease.Instance;
        public NotificationHistoryVM Notifications { get; }
        public HistoryEventFilter EventFilter { get; }
        public GridSize GridSize => settingsStore.HistoryViewSettings.GridSize;

        public ICommand LoadOlderCommand { get; }
        public ICommand CopySummaryCommand { get; }
        public ICommand CopyJsonCommand { get; }
        public ICommand CopySystemCommand { get; }

        public IReadOnlyList<HistoryTimeOption> TimeOptions { get; } =
        [
            new(Loc.Get("All"), HistoryTimeSpan.All),
            new(Loc.Get("Last Hour"), HistoryTimeSpan.LastHour),
            new(Loc.Get("Last 24 Hours"), HistoryTimeSpan.LastDay),
            new(Loc.Get("Last 7 Days"), HistoryTimeSpan.LastWeek),
            new(Loc.Get("Last 30 Days"), HistoryTimeSpan.LastMonth),
            new(Loc.Get("Last 180 Days"), HistoryTimeSpan.LastSixMonths),
            new(Loc.Get("Last Year"), HistoryTimeSpan.LastYear),
        ];

        public HistoryTimeSpan SelectedTime
        {
            get => settingsStore.HistoryViewSettings.TimeSpan;
            set
            {
                if (settingsStore.HistoryViewSettings.TimeSpan == value)
                    return;
                settingsStore.HistoryViewSettings.TimeSpan = value;
                OnPropertyChanged(nameof(SelectedTime));
                _ = ReloadAsync();
            }
        }

        private string searchText = string.Empty;
        public string SearchText
        {
            get => searchText;
            set
            {
                if (searchText == value)
                    return;
                searchText = value;
                OnPropertyChanged(nameof(SearchText));
                searchTimer.Stop();
                searchTimer.Start();
            }
        }

        public bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);

        private ListCollectionView entriesView;
        /// <summary>Newest first.</summary>
        public ListCollectionView EntriesView
        {
            get => entriesView;
            private set
            {
                entriesView = value;
                OnPropertyChanged(nameof(EntriesView));
            }
        }

        private bool isLoading;
        public bool IsLoading
        {
            get => isLoading;
            private set
            {
                isLoading = value;
                OnPropertyChanged(nameof(IsLoading));
                UpdateStatus();
            }
        }

        private bool hasOlder;
        public bool CanLoadOlder => hasOlder && !IsLoading;

        private string status = string.Empty;
        public string Status
        {
            get => status;
            private set
            {
                status = value;
                OnPropertyChanged(nameof(Status));
            }
        }

        private DateTime GetStartTime()
        {
            var now = DateTime.UtcNow;
            return SelectedTime switch
            {
                HistoryTimeSpan.LastHour => now.AddHours(-1),
                HistoryTimeSpan.LastDay => now.AddDays(-1),
                HistoryTimeSpan.LastWeek => now.AddDays(-7),
                HistoryTimeSpan.LastMonth => now.AddDays(-30),
                HistoryTimeSpan.LastSixMonths => now.AddDays(-180),
                HistoryTimeSpan.LastYear => now.AddYears(-1),
                _ => DateTime.MinValue
            };
        }

        /// <summary>Starts again from the newest event.</summary>
        public async Task ReloadAsync()
        {
            filterTimer.Stop();
            if (disposed || !historyStore.IsLive)
                return;

            loadCancellation.Cancel();
            loadCancellation = new();
            reloading = true;

            var page = await GetPageAsync(DateTime.MaxValue, loadCancellation.Token);
            if (page is null)
                return;

            // From here to the end is on the UI thread without a break, so no live event can be missed or added twice
            loadedKeys.Clear();
            var start = GetStartTime();
            var live = historyStore.GetLiveEntries().Where(x => x.TimeStamp >= start && EventFilter.IsShown(x.EventType));
            entries = new(live.Reverse().Concat(page).Where(x => loadedKeys.Add(x.Key)));
            EntriesView = CreateView();
            reloading = false;
            IsLoading = false;
        }

        /// <summary>Adds the next page of older events to the end.</summary>
        public async Task LoadOlderAsync()
        {
            if (disposed || !CanLoadOlder)
                return;

            var page = await GetPageAsync(oldestLoaded, loadCancellation.Token);
            if (page is null)
                return;

            foreach (var entry in page.Where(x => loadedKeys.Add(x.Key)))
                entries.Add(entry);

            IsLoading = false;
        }

        /// <returns>Null if a newer load has replaced this one, or it failed.</returns>
        private async Task<List<HistoryEntry>?> GetPageAsync(DateTime before, CancellationToken ct)
        {
            IsLoading = true;
            var commanderId = settingsStore.SelectedCommanderID;
            var types = EventFilter.ShownEvents;
            var start = GetStartTime();
            var count = IsSearching ? SearchPageSize : PageSize;

            try
            {
                var page = await Task.Run(async () =>
                {
                    var rows = await database.GetJournalPage(commanderId, types, start, before, count, ct);
                    return rows.ConvertAll(HistoryEntry.FromDatabase);
                }, ct);

                if (ct.IsCancellationRequested)
                    return null;

                hasOlder = page.Count >= count;
                if (page.Count > 0)
                    oldestLoaded = page[^1].TimeStamp;
                return page;
            }
            catch (Exception) when (ct.IsCancellationRequested)
            {
                return null;
            }
            catch (Exception ex)
            {
                appLog.Error("History", "Failed to load journal history", ex);
                reloading = false;
                IsLoading = false;
                Status = Loc.Get("Could not load the history, see the app log");
                return null;
            }
        }

        private ListCollectionView CreateView() => new(entries)
        {
            Filter = x => !IsSearching || (x is HistoryEntry entry && entry.Matches(SearchText.Trim()))
        };

        private void UpdateStatus()
        {
            OnPropertyChanged(nameof(CanLoadOlder));
            CommandManager.InvalidateRequerySuggested();

            if (IsLoading)
                Status = Loc.Get("Loading...");
            else if (IsSearching)
                Status = Loc.Format($"{EntriesView.Count:N0} of {entries.Count:N0} loaded events match");
            else
                Status = Loc.Format($"{entries.Count:N0} events loaded");
        }

        private void OnEntryAdded(object? sender, HistoryEntry entry)
        {
            // A reload in progress will pick this up from the store when it finishes
            if (disposed || reloading || !historyStore.IsLive || !EventFilter.IsShown(entry.EventType) || !loadedKeys.Add(entry.Key))
                return;

            entries.Insert(0, entry);
            if (!IsLoading)
                UpdateStatus();
        }

        private void OnStoreLive(object? sender, bool live)
        {
            if (disposed || !live)
                return;

            OnModelLive(true);
            _ = ReloadAsync();
        }

        private void OnEventFilterChanged(object? sender, EventArgs e)
        {
            filterTimer.Stop();
            filterTimer.Start();
        }

        private void OnFilterTimer(object? sender, EventArgs e) => _ = ReloadAsync();

        private void OnSearchTimer(object? sender, EventArgs e)
        {
            searchTimer.Stop();
            EntriesView.Refresh();
            if (!IsLoading)
                UpdateStatus();
        }

        private static void Copy(string text) => ODMVVM.Helpers.OperatingSystem.SetStringToClipboard(text);

        private static string FormatJson(string json)
        {
            try
            {
                return JToken.Parse(json).ToString(Formatting.Indented);
            }
            catch (JsonException)
            {
                return json;
            }
        }

        public override void Dispose()
        {
            if (disposed)
                return;

            disposed = true;
            loadCancellation.Cancel();
            searchTimer.Stop();
            filterTimer.Stop();
            historyStore.EntryAdded -= OnEntryAdded;
            historyStore.StoreLive -= OnStoreLive;
            EventFilter.Changed -= OnEventFilterChanged;
            Notifications.Dispose();
            appLogLease.Dispose();
        }

        public override string ToString() => Loc.Get("History");
    }
}
