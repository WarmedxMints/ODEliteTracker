using ODEliteTracker.Extensions;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.BGS;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODMVVM.Commands;
using ODMVVM.Controls.Charts;
using ODMVVM.Helpers;
using ODMVVM.Models.Influence;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.BGS
{
    public sealed class InfluenceFactionVM(FactionInfluence faction, int colour, double? before) : ODObservableObject
    {
        public string Name => faction.Name;
        public string Influence { get; } = faction.Influence is { } now ? $"{now * 100:N1}%" : Loc.Get("Retreated");
        /// <summary>Since the start of what is shown</summary>
        public string Change { get; } = faction.Influence is { } now && before is { } then && Math.Round((now - then) * 100, 1) is var change && change != 0 ? $"{change:+0.0;-0.0}" : string.Empty;
        /// <summary>The states only if there are any</summary>
        public string Details { get; } = string.Join(" - ", new[]
        {
            faction.Government.SplitCamelCase(),
            faction.Allegiance,
            faction.Active.Count == 0 ? string.Empty : Loc.Format($"Active: {Join(faction.Active)}"),
            faction.Pending.Count == 0 ? string.Empty : Loc.Format($"Pending: {Join(faction.Pending)}"),
            faction.Recovering.Count == 0 ? string.Empty : Loc.Format($"Recovering: {Join(faction.Recovering)}"),
        }.Where(x => x.Length > 0));
        public int Colour => colour;

        private LineChartLine? line;
        public LineChartLine Line => line ??= new(faction.Name, colour, [.. faction.Samples.Select(x => new LineChartPoint(x.Time, x.Influence * 100, GetNote(x), x.IsAfterGap))]);

        private bool isShown = true;
        public bool IsShown
        {
            get => isShown;
            set
            {
                isShown = value;
                OnPropertyChanged(nameof(IsShown));
            }
        }

        private static string GetNote(InfluenceSample sample)
        {
            var states = sample.States.Count == 0 ? Loc.Get("None") : Join(sample.States);
            return Loc.Format($"Active States: {states}");
        }

        private static string Join(IReadOnlyList<string> states) => string.Join(", ", states.Select(x => x.SplitCamelCase()));
    }

    /// <summary>
    /// How the influence of the selected system's factions has changed, from the journals and what our server got from EDDN.
    /// Nothing is read or asked for until the tab is on screen
    /// </summary>
    public sealed class InfluenceVM : ODObservableObject, IDisposable
    {
        private const string LogCategory = "BGS";

        /// <summary>For going through the list of systems with the arrow keys</summary>
        private static readonly TimeSpan pause = TimeSpan.FromMilliseconds(250);
        private static readonly TimeSpan refreshEvery = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan retryAfter = TimeSpan.FromMinutes(1);

        private readonly InfluenceHistoryService service;
        private readonly SettingsStore settings;
        private readonly AppLogService appLog;
        private readonly HashSet<string> hidden = [];
        private readonly Dictionary<string, int> colours = [];
        private CancellationTokenSource? loading;
        private BGSStarSystem? system;
        private int visitCount;
        private List<FactionVisit> stored = [];
        private ServerFactions? server;
        private InfluenceHistory? history;
        private bool isShown;
        private bool isLoading;
        private bool isServerDown;
        private bool hasLoggedProblem;

        public InfluenceVM(InfluenceHistoryService service, SettingsStore settings, AppLogService appLog)
        {
            this.service = service;
            this.settings = settings;
            this.appLog = appLog;
            SetDaysCommand = new ODRelayCommand<string>(x => Days = int.Parse(x));
            ToggleCommand = new ODRelayCommand<InfluenceFactionVM>(OnToggle);
        }

        public void Dispose() => SetShown(false);

        public ICommand SetDaysCommand { get; }
        public ICommand ToggleCommand { get; }

        public IReadOnlyList<InfluenceFactionVM> Factions { get; private set; } = [];
        public LineChartData? Chart { get; private set; }
        public bool HasChart => Chart is not null;
        /// <summary>Why there is no chart, or where it is from</summary>
        public string Message { get; private set; } = string.Empty;

        /// <summary>0 for all of them</summary>
        public int Days
        {
            get => settings.BGSViewSettings.InfluenceDays;
            private set
            {
                settings.BGSViewSettings.InfluenceDays = value;
                OnPropertyChanged(nameof(Days));
                UpdateDays();
                UpdateFactions();
            }
        }
        public bool Is30Days => Days == 30;
        public bool Is90Days => Days == 90;
        public bool IsAllDays => Days == 0;

        private void UpdateDays()
        {
            OnPropertyChanged(nameof(Is30Days));
            OnPropertyChanged(nameof(Is90Days));
            OnPropertyChanged(nameof(IsAllDays));
        }

        internal void SetShown(bool value)
        {
            if (isShown == value)
                return;
            isShown = value;

            if (isShown)
                Load();
            else
                Stop();
        }

        /// <param name="value">The same one again if there is something new about it</param>
        internal void SetSystem(BGSStarSystem? value)
        {
            if (system?.Address != value?.Address)
            {
                system = value;
                visitCount = value?.TickData.Count ?? 0;
                stored = [];
                server = null;
                history = null;
                isServerDown = false;
                hidden.Clear();
                colours.Clear();
                Update();
                Load();
                return;
            }
            system = value;
            if (value is null || visitCount == value.TickData.Count)
                return;
            visitCount = value.TickData.Count;
            Update();
        }

        private void Stop()
        {
            loading?.Cancel();
            loading?.Dispose();
            loading = null;
        }

        private void Load()
        {
            Stop();
            if (isShown && system is not null)
                _ = LoadAsync(system.Address, (loading = new()).Token);
        }

        /// <summary>The journals first, as they are quick, and then the server for as long as the tab is open</summary>
        private async Task LoadAsync(ulong address, CancellationToken token)
        {
            try
            {
                isLoading = true;
                Update();
                await Task.Delay(pause, token);

                try
                {
                    var visits = await service.GetVisitsAsync(address, token);
                    token.ThrowIfCancellationRequested();
                    stored = visits;
                    if (stored.Count > 0)
                        Update();
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    appLog.Error(LogCategory, "The influence in the journals could not be read", ex);
                }

                while (true)
                {
                    try
                    {
                        var factions = await service.GetFactionsAsync(address, token);
                        token.ThrowIfCancellationRequested();
                        server = factions;
                        isServerDown = false;
                    }
                    // It throws the same for taking too long as for being cancelled
                    catch (Exception ex) when (token.IsCancellationRequested == false)
                    {
                        if (hasLoggedProblem == false)
                            appLog.Warn(LogCategory, $"The influence history could not be loaded from the server: {ex.Message}");
                        hasLoggedProblem = true;
                        isServerDown = true;
                    }
                    isLoading = false;
                    Update();
                    await Task.Delay(isServerDown ? retryAfter : refreshEvery, token);
                }
            }
            catch (OperationCanceledException) { }
        }

        private void Update()
        {
            // It is done when the tab is opened
            if (isShown == false)
                return;

            // The newest visit may not be in the database yet
            var recent = system?.TickData.ToArray().Where(x => x.Factions.Count > 0).Select(x => x.Factions.ToVisit(x.VisitedTimes[0])) ?? [];
            history = system is null ? null : InfluenceHistory.Create(stored.Concat(recent), server);

            // They keep their colours when the strongest changes
            foreach (var faction in history?.Factions ?? [])
                colours.TryAdd(faction.Name, colours.Count);

            UpdateFactions();
            Message = GetMessage();
            OnPropertyChanged(nameof(Message));
        }

        private string GetMessage()
        {
            if (system is null)
                return Loc.Get("Select a system");
            if (history is null)
                return isLoading ? Loc.Get("Loading") : isServerDown ? Loc.Get("The server can't be reached, and you have no visits here") : Loc.Get("Nothing is known about factions here");

            var seen = history.LastSeen.AddYears(1286).ToString("dd MMM yyyy HH:mm");
            if (isServerDown)
                return Loc.Format($"The server can't be reached, so this is only from your own visits. Last seen {seen}");
            return Loc.Format($"From EDDN and your own visits. Last seen {seen}");
        }

        private void UpdateFactions()
        {
            var from = Days == 0 ? DateTime.MinValue : DateTime.UtcNow.AddDays(-Days);
            Factions = [.. (history?.Factions ?? []).Where(x => x.Influence is not null || x.Samples.Any(s => s.Influence is not null && s.Time >= from))
                                                    .Select(x => new InfluenceFactionVM(x, colours[x.Name], GetInfluence(x, from)) { IsShown = hidden.Contains(x.Name) == false })];
            OnPropertyChanged(nameof(Factions));
            UpdateChart();
        }

        /// <summary>What it was then, or when it was first seen if that was later</summary>
        private static double? GetInfluence(FactionInfluence faction, DateTime time)
            => (faction.Samples.LastOrDefault(x => x.Time <= time) ?? faction.Samples.FirstOrDefault())?.Influence ?? faction.Samples.FirstOrDefault(x => x.Time >= time && x.Influence is not null)?.Influence;

        private void UpdateChart()
        {
            Chart = Factions.Count == 0 ? null : new($"{system?.Address}", Days, [.. Factions.Where(x => x.IsShown).Select(x => x.Line)]);
            OnPropertyChanged(nameof(Chart));
            OnPropertyChanged(nameof(HasChart));
        }

        private void OnToggle(InfluenceFactionVM faction)
        {
            if (hidden.Remove(faction.Name) == false)
                hidden.Add(faction.Name);
            faction.IsShown = hidden.Contains(faction.Name) == false;
            UpdateChart();
        }
    }
}
