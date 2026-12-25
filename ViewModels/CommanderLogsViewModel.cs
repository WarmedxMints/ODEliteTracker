using EliteJournalReader;
using ODEliteTracker.Database;
using ODEliteTracker.Extensions;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.CommanderLogs;
using ODEliteTracker.Models.History;
using ODEliteTracker.Services;
using ODEliteTracker.Services.CommanderLogs;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.CommanderLogs;
using ODJournalDatabase.Database.Interfaces;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Windows.Input;
using System.Windows.Threading;

namespace ODEliteTracker.ViewModels
{
    public enum CommanderLogTab
    {
        Session,
        History,
        Flight,
        Missions,
        Combat,
        Statistics
    }

    /// <summary>What the commander has done, in this session and since their journals start.</summary>
    public sealed class CommanderLogsViewModel : ODViewModel
    {
        private readonly HistoryStore historyStore;
        private readonly SettingsStore settingsStore;
        private readonly SharedDataStore sharedData;
        private readonly ODEliteTrackerDatabaseProvider database;
        private readonly AppLogService appLog;
        private readonly DispatcherTimer liveTimer;
        private readonly DispatcherTimer minuteTimer;
        // Not yet added to the logs, oldest first
        private readonly List<HistoryEntry> waiting = [];

        private CancellationTokenSource loadCancellation = new();
        private CommanderLogBuilder? logs;
        private SessionReader? session;
        private readonly HashSet<(string Filename, long Offset)> liveKeys = [];
        private bool loadingLogs;
        private bool readingSession;
        private bool sessionChanged;
        private bool disposed;

        public CommanderLogsViewModel(HistoryStore historyStore,
                                      SettingsStore settingsStore,
                                      SharedDataStore sharedData,
                                      IODDatabaseProvider database,
                                      NotificationService notificationService,
                                      AppLogService appLog)
        {
            this.historyStore = historyStore;
            this.settingsStore = settingsStore;
            this.sharedData = sharedData;
            this.database = (ODEliteTrackerDatabaseProvider)database;
            this.appLog = appLog;

            History = new(appLog);
            History.PropertyChanged += OnHistoryChanged;
            Flights = new(new(Loc.Get("All"), _ => true),
                          new(Loc.Get("Jumps"), x => x.Event == FlightEvent.Jump),
                          new(Loc.Get("Docked"), x => x.Event == FlightEvent.Docked),
                          new(Loc.Get("Carrier Jumps"), x => x.Event == FlightEvent.CarrierJump));
            Missions = new(new(Loc.Get("All"), _ => true),
                           new(Loc.Get("Active"), x => x.State == MissionState.Active),
                           new(Loc.Get("Completed"), x => x.State == MissionState.Completed),
                           new(Loc.Get("Failed"), x => x.State == MissionState.Failed),
                           new(Loc.Get("Abandoned"), x => x.State == MissionState.Abandoned),
                           new(Loc.Get("Expired"), x => x.State == MissionState.Expired));
            Combat = new(new(Loc.Get("All"), _ => true),
                         new(Loc.Get("Players"), x => x.IsPlayer),
                         new(Loc.Get("NPCs"), x => !x.IsPlayer && !x.IsThargoid && x.Name.Length > 0),
                         new(Loc.Get("Thargoids"), x => x.IsThargoid));

            CopySystemCommand = new ODRelayCommand<LogRow>(x => notificationService.SetClipboard(x.SystemName));

            // One jump or scan gives many events at once
            liveTimer = new() { Interval = TimeSpan.FromSeconds(1) };
            liveTimer.Tick += (_, _) => OnLiveTimer();
            // Missions run out without an event
            minuteTimer = new() { Interval = TimeSpan.FromMinutes(1) };
            minuteTimer.Tick += (_, _) => UpdateActiveMissions();
            minuteTimer.Start();

            historyStore.EntryAdded += OnEntryAdded;
            historyStore.StoreLive += OnStoreLive;

            if (historyStore.IsLive)
                LoadTab();
        }

        public override bool IsLive => historyStore.IsLive;

        public LogListVM<FlightLogRow> Flights { get; }
        public LogListVM<MissionLogRow> Missions { get; }
        public LogListVM<CombatLogRow> Combat { get; }
        public ICommand CopySystemCommand { get; }

        private CommanderLogTab selectedTab;
        public CommanderLogTab SelectedTab
        {
            get => selectedTab;
            set
            {
                if (!SetProperty(ref selectedTab, value))
                    return;
                LoadTab();
                OnPropertyChanged(nameof(IsLoading));
            }
        }

        public SessionLogVM Session { get; } = new(5);
        public SessionHistoryVM History { get; }

        private IReadOnlyList<IReadOnlyList<LogGroup>> statistics = [];
        /// <summary>The sections, shared out between columns of about the same length.</summary>
        public IReadOnlyList<IReadOnlyList<LogGroup>> Statistics { get => statistics; private set => SetProperty(ref statistics, value); }

        private string statisticsStatus = string.Empty;
        public string StatisticsStatus { get => statisticsStatus; private set => SetProperty(ref statisticsStatus, value); }

        /// <summary>The open tab has nothing to show yet.</summary>
        public bool IsLoading => SelectedTab switch
        {
            CommanderLogTab.Session => readingSession && Session.IsEmpty,
            CommanderLogTab.History => History.IsLoading,
            CommanderLogTab.Statistics => false,
            _ => loadingLogs
        };

        #region Loading
        /// <summary>Each tab is only read when it is first opened.</summary>
        private void LoadTab()
        {
            if (disposed || !historyStore.IsLive)
                return;

            switch (SelectedTab)
            {
                case CommanderLogTab.Session:
                    if (session is null)
                        _ = ReadSessionAsync();
                    break;
                case CommanderLogTab.History:
                    LoadHistory();
                    break;
                case CommanderLogTab.Statistics:
                    if (Statistics.Count == 0)
                        _ = LoadStatisticsAsync();
                    break;
                default:
                    if (logs is null && !loadingLogs)
                        _ = LoadLogsAsync();
                    break;
            }
        }

        private async Task LoadLogsAsync()
        {
            loadingLogs = true;
            OnPropertyChanged(nameof(IsLoading));
            var ct = loadCancellation.Token;
            var commanderId = settingsStore.SelectedCommanderID;

            try
            {
                var (builder, saved) = await Task.Run(() => ReadLogsAsync(commanderId, ct), ct);
                if (ct.IsCancellationRequested)
                    return;

                liveKeys.Clear();
                // From here is on the UI thread without a break, so no live event is missed or added twice
                foreach (var entry in historyStore.GetLiveEntries())
                {
                    if (CommanderLogBuilder.EventTypes.ContainsKey(entry.EventType) && liveKeys.Add(entry.Key) && !saved.Contains(entry.Key))
                        builder.Add(GetEvent(entry));
                }
                waiting.Clear();
                logs = builder;

                UpdateDistances();
                Flights.Show(Enumerable.Reverse(builder.Flights));
                Missions.Show(builder.Missions.OrderByDescending(x => x.LastChange).ThenByDescending(x => x.Order));
                Combat.Show(Enumerable.Reverse(builder.Combat));
            }
            catch (Exception) when (ct.IsCancellationRequested)
            {
                // The commander changed or the view closed
            }
            catch (Exception ex)
            {
                appLog.Error("Commander Logs", "Failed to load the commander logs", ex);
            }
            finally
            {
                if (!ct.IsCancellationRequested)
                {
                    loadingLogs = false;
                    OnPropertyChanged(nameof(IsLoading));
                }
            }
        }

        private async Task<(CommanderLogBuilder Builder, HashSet<(string, long)> Saved)> ReadLogsAsync(int commanderId, CancellationToken ct)
        {
            var events = new List<LogEvent>();
            await foreach (var entry in database.GetJournalStarts(commanderId, CommanderLogBuilder.EventTypes, ct))
                events.Add(new((JournalTypeEnum)entry.EventTypeId, DateTime.SpecifyKind(entry.TimeStamp, DateTimeKind.Utc), entry.Filename, entry.Offset, entry.EventData));

            events.Sort((x, y) => x.Time.CompareTo(y.Time) is var time && time != 0 ? time
                                : string.CompareOrdinal(x.Filename, y.Filename) is var file && file != 0 ? file
                                : x.Offset.CompareTo(y.Offset));
            ct.ThrowIfCancellationRequested();

            var builder = new CommanderLogBuilder(sharedData.GetCarrierName);
            foreach (var evt in events)
                builder.Add(evt);

            return (builder, [.. events.Select(x => (x.Filename, x.Offset))]);
        }

        private static LogEvent GetEvent(HistoryEntry entry) => new(entry.EventType, entry.TimeStamp, entry.Key.Filename, entry.Key.Offset, entry.Json);

        private async Task ReadSessionAsync()
        {
            if (readingSession)
            {
                sessionChanged = true;
                return;
            }
            readingSession = true;
            var ct = loadCancellation.Token;
            var reader = session ??= new(database, settingsStore.SelectedCommanderID, sharedData.GetCarrierName);
            OnPropertyChanged(nameof(IsLoading));

            try
            {
                do
                {
                    sessionChanged = false;
                    var filename = historyStore.GetLiveEntries().LastOrDefault()?.Key.Filename;
                    var result = await Task.Run(() => reader.Read(filename), ct);
                    if (ct.IsCancellationRequested)
                        return;
                    if (result is not null)
                        Session.Show(result);
                }
                while (sessionChanged);
            }
            catch (Exception) when (ct.IsCancellationRequested)
            {
                // The commander changed or the view closed
            }
            catch (Exception ex)
            {
                appLog.Error("Commander Logs", "Failed to read the session", ex);
            }
            finally
            {
                if (!ct.IsCancellationRequested)
                {
                    readingSession = false;
                    OnPropertyChanged(nameof(IsLoading));
                }
            }
        }

        /// <summary>The session being played is left out until the game closes.</summary>
        private void LoadHistory()
        {
            var entries = historyStore.GetLiveEntries();
            var last = entries.LastOrDefault();
            var session = last is null ? null : SessionJournal.GetSession(last.Key.Filename);
            var isOver = last?.EventType == JournalTypeEnum.Shutdown;
            // What happened live is only saved when the game starts again. The last event is there for when it ended
            var unsaved = !isOver ? [] : entries.Where(x => x == last || (x.EventType == JournalTypeEnum.LoadGame && SessionJournal.GetSession(x.Key.Filename) == session))
                .Select(x => new SessionLogin(session!, x.TimeStamp, last!.TimeStamp, x == last ? string.Empty : x.Json)).ToList();
            _ = History.LoadAsync(new(database, settingsStore.SelectedCommanderID, sharedData.GetCarrierName), isOver ? null : session, unsaved);
        }

        private void OnHistoryChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SessionHistoryVM.IsLoading))
                OnPropertyChanged(nameof(IsLoading));
        }

        private async Task LoadStatisticsAsync()
        {
            const int columns = 4;
            var ct = loadCancellation.Token;
            var commanderId = settingsStore.SelectedCommanderID;

            try
            {
                var live = historyStore.GetLiveEntries().LastOrDefault(x => x.EventType == JournalTypeEnum.Statistics);
                var (json, time) = live is not null
                    ? (live.Json, live.TimeStamp)
                    : await Task.Run(() => database.GetLatestEvent(commanderId, JournalTypeEnum.Statistics) is { } saved ? (saved.EventData, saved.TimeStamp) : (string.Empty, default));
                if (ct.IsCancellationRequested)
                    return;

                if (json.Length == 0)
                {
                    StatisticsStatus = Loc.Get("The game has not written any statistics yet");
                    return;
                }

                Statistics = LogGroup.Share(GameStatistics.Read(json), columns);
                StatisticsStatus = Loc.Format($"From the last login, {LogRow.GetDisplayTime(DateTime.SpecifyKind(time, DateTimeKind.Utc))}. The game only updates these when you log in");
            }
            catch (Exception ex)
            {
                appLog.Error("Commander Logs", "Failed to read the statistics", ex);
            }
        }
        #endregion

        #region Live
        private void OnEntryAdded(object? sender, HistoryEntry entry)
        {
            if (disposed || !historyStore.IsLive)
                return;

            if (CommanderLogBuilder.EventTypes.ContainsKey(entry.EventType))
                waiting.Add(entry);
            if (entry.EventType == JournalTypeEnum.Statistics && Statistics.Count > 0)
                _ = LoadStatisticsAsync();
            if (!liveTimer.IsEnabled)
                liveTimer.Start();
        }

        private void OnLiveTimer()
        {
            liveTimer.Stop();
            if (disposed || !historyStore.IsLive)
                return;

            if (session is not null)
                _ = ReadSessionAsync();
            if (SelectedTab == CommanderLogTab.History)
                LoadHistory();
            AddWaiting();
        }

        private void AddWaiting()
        {
            // While loading they are picked up at the end, and before that there is nothing to add them to
            if (logs is null)
            {
                waiting.Clear();
                return;
            }

            var position = logs.Position;
            foreach (var entry in waiting)
            {
                if (!liveKeys.Add(entry.Key))
                    continue;

                var (flights, missions, combat) = (logs.Flights.Count, logs.Missions.Count, logs.Combat.Count);
                logs.Add(GetEvent(entry));

                foreach (var row in logs.Flights.Skip(flights))
                {
                    row.UpdateDistance(logs.Position);
                    Flights.Add(row);
                }
                foreach (var row in logs.Missions.Skip(missions))
                    Missions.Add(row);
                foreach (var row in logs.Combat.Skip(combat))
                    Combat.Add(row);
                logs.ChangedMission?.Refresh();
            }
            waiting.Clear();

            if (logs.Position != position)
            {
                UpdateDistances();
                Flights.RefreshIfSortedBy(nameof(FlightLogRow.Distance));
            }
        }

        private void UpdateDistances()
        {
            foreach (var row in logs?.Flights ?? [])
                row.UpdateDistance(logs!.Position);
        }

        private void UpdateActiveMissions()
        {
            var now = DateTime.UtcNow;
            foreach (var mission in logs?.Missions ?? [])
            {
                if (mission.Finished is null && mission.Expiry is { } expiry && expiry < now && expiry > now.AddMinutes(-2))
                    mission.Refresh();
            }
        }

        private void OnStoreLive(object? sender, bool live)
        {
            if (disposed)
                return;

            if (!live)
            {
                Reset();
                return;
            }
            OnModelLive(true);
            LoadTab();
        }

        /// <summary>For another commander.</summary>
        private void Reset()
        {
            loadCancellation.Cancel();
            loadCancellation = new();
            liveTimer.Stop();
            waiting.Clear();
            logs = null;
            session = null;
            liveKeys.Clear();
            loadingLogs = false;
            readingSession = false;
            Session.Show(null);
            History.Clear();
            OnPropertyChanged(nameof(IsLoading));
            Statistics = [];
            Flights.Clear();
            Missions.Clear();
            Combat.Clear();
        }
        #endregion

        public override void Dispose()
        {
            if (disposed)
                return;

            disposed = true;
            loadCancellation.Cancel();
            liveTimer.Stop();
            minuteTimer.Stop();
            History.PropertyChanged -= OnHistoryChanged;
            History.Dispose();
            Flights.Dispose();
            Missions.Dispose();
            Combat.Dispose();
            historyStore.EntryAdded -= OnEntryAdded;
            historyStore.StoreLive -= OnStoreLive;
        }

        public override string ToString() => Loc.Get("Commander Logs");
    }
}
