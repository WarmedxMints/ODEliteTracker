using ODEliteTracker.Localisation;
using ODEliteTracker.Models.CommanderLogs;
using ODEliteTracker.Services;
using ODEliteTracker.Services.CommanderLogs;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.CommanderLogs
{
    /// <summary>The sessions of one commander before this one, and what was done in the chosen one.</summary>
    public sealed class SessionHistoryVM(AppLogService appLog) : ODObservableObject, IDisposable
    {
        // Most are read before then, and it would only flash
        private static readonly TimeSpan loadingDelay = TimeSpan.FromMilliseconds(300);

        private CancellationTokenSource listCancellation = new();
        private CancellationTokenSource readCancellation = new();
        private SessionHistory? history;
        private string? current;
        private bool isLoaded;

        public LogListVM<SessionHistoryRow> Sessions { get; } = new(new LogFilter<SessionHistoryRow>(Loc.Get("All"), _ => true));
        public SessionLogVM Log { get; } = new(4);

        private SessionHistoryRow? selected;
        public SessionHistoryRow? Selected
        {
            get => selected;
            set
            {
                // The list clears it when a search leaves it out, and it is still the one being shown
                if (value is null || !SetProperty(ref selected, value))
                    return;
                _ = ReadAsync(value);
            }
        }

        private bool isLoading;
        public bool IsLoading { get => isLoading; private set => SetProperty(ref isLoading, value); }

        /// <summary>Lists the sessions, unless they are already.</summary>
        /// <param name="current">The session being played, which has a tab of its own. Null if the game isn't running.</param>
        /// <param name="unsaved">The logins of the one that has just closed.</param>
        public async Task LoadAsync(SessionHistory newHistory, string? current, IReadOnlyList<SessionLogin> unsaved)
        {
            if (isLoaded && current == this.current)
                return;

            isLoaded = true;
            this.current = current;
            history ??= newHistory;
            var source = history;
            listCancellation.Cancel();
            listCancellation = new();
            var ct = listCancellation.Token;
            IsLoading = selected is null;

            try
            {
                var rows = await Task.Run(() => source.GetSessions(unsaved), ct);
                if (ct.IsCancellationRequested)
                    return;

                rows.RemoveAll(x => x.Session.Equals(current, StringComparison.OrdinalIgnoreCase));
                Sessions.Show(rows);
                var kept = rows.Find(x => x.Session == selected?.Session);
                if (kept is not null)
                {
                    // Already shown, so only the list needs to know
                    selected = kept;
                    OnPropertyChanged(nameof(Selected));
                    return;
                }
                IsLoading = false;
                Selected = rows.FirstOrDefault();
            }
            catch (Exception) when (ct.IsCancellationRequested)
            {
                // Listed again, or the commander changed
            }
            catch (Exception ex)
            {
                isLoaded = false;
                IsLoading = false;
                appLog.Error("Commander Logs", "Failed to list the sessions", ex);
            }
        }

        private async Task ReadAsync(SessionHistoryRow row)
        {
            readCancellation.Cancel();
            readCancellation = new();
            var ct = readCancellation.Token;
            if (history is not { } source)
                return;

            try
            {
                var reading = Task.Run(() => source.Read(row.Session, ct), ct);
                await Task.WhenAny(reading, Task.Delay(loadingDelay, ct));
                if (!ct.IsCancellationRequested && !reading.IsCompleted)
                    IsLoading = true;

                var log = await reading;
                if (ct.IsCancellationRequested)
                    return;
                Log.Show(log);
                IsLoading = false;
            }
            catch (Exception) when (ct.IsCancellationRequested)
            {
                // Another one was chosen
            }
            catch (Exception ex)
            {
                Log.Show(null);
                IsLoading = false;
                appLog.Error("Commander Logs", "Failed to read a session", ex);
            }
        }

        /// <summary>For another commander.</summary>
        public void Clear()
        {
            listCancellation.Cancel();
            readCancellation.Cancel();
            history = null;
            current = null;
            isLoaded = false;
            selected = null;
            OnPropertyChanged(nameof(Selected));
            IsLoading = false;
            Sessions.Clear();
            Log.Show(null);
        }

        public void Dispose()
        {
            listCancellation.Cancel();
            readCancellation.Cancel();
            Sessions.Dispose();
        }
    }
}
