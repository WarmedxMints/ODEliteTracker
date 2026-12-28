using EliteJournalReader;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;

namespace ODEliteTracker.EventServer
{
    /// <param name="Json">The event with where the commander was, as it is sent.</param>
    public sealed record EventServerItem(string Commander, string GameVersion, JournalTypeEnum Type, string Json);

    /// <summary>Sends journal events to the user's own server. They wait if it can't be reached, and are kept if the app is closed.</summary>
    public sealed class EventServerService : IDisposable
    {
        private const string LogCategory = "Event Server";
        private const string AppName = "ODEliteTracker";
        private const int MostWaiting = 10_000;
        private const int MostInMessage = 100;
        private const int MostCharacters = 1_000_000;
        private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(5);
        /// <summary>Sent when nothing new has come for this long, so that things sold one after another go together.</summary>
        private static readonly TimeSpan QuietTime = TimeSpan.FromSeconds(5);
        /// <summary>Sent after this long even if there is always something new.</summary>
        private static readonly TimeSpan LongestHold = TimeSpan.FromSeconds(30);

        /// <summary>A copy, as the settings are changed by the user while events arrive.</summary>
        private sealed record Choices(Uri? Address, string Code, HashSet<string> Commanders, HashSet<JournalTypeEnum> Events)
        {
            public bool Includes(string commander, JournalTypeEnum type)
                => Address is not null && Commanders.Contains(commander) && Events.Contains(type) && EventServerEvents.CanSend(type);
        }

        private sealed record WaitingFile(string Address, List<EventServerItem> Events);

        private readonly HttpClient httpClient;
        private readonly AppLogService appLog;
        private readonly Func<EventServerSettings> getSettings;
        private readonly string waitingFile;
        private readonly string appVersion;
        private readonly Timer timer;
        private readonly SemaphoreSlim sendLock = new(1, 1);
        private readonly Lock dataLock = new();
        private readonly List<EventServerItem> waiting = [];
        private volatile Choices choices = new(null, string.Empty, [], []);
        private bool waitingFileRead;
        private bool waitingFileWritten;
        private DateTime retryAfterUtc;
        private int failures;
        private int mostInMessage = MostInMessage;
        // Milliseconds since Windows started, as the clock can be changed. Those from the last run are sent straight away
        private long firstAdded;
        private long lastAdded;

        /// <param name="httpClient">Should not follow redirects, or events could end up at an address the user didn't enter.</param>
        /// <param name="waitingFile">Where to keep what was not sent when the app is closed.</param>
        public EventServerService(HttpClient httpClient, AppLogService appLog, Func<EventServerSettings> getSettings, string waitingFile, string appVersion)
        {
            this.httpClient = httpClient;
            this.appLog = appLog;
            this.getSettings = getSettings;
            this.waitingFile = waitingFile;
            this.appVersion = appVersion;
            timer = new Timer(_ => _ = SendWaitingAsync(CancellationToken.None), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        }

        /// <summary>Can be raised on any thread.</summary>
        public event EventHandler? StateChanged;

        /// <summary>Goes up when the settings are applied, as another server or one turned on again won't have what was sent before.</summary>
        public int SettingsVersion => settingsVersion;
        private volatile int settingsVersion;

        public string Status { get; private set; } = string.Empty;
        /// <summary>The last message the server accepted.</summary>
        public string LastSent { get; private set; } = string.Empty;

        public int WaitingCount
        {
            get
            {
                lock (dataLock)
                    return waiting.Count;
            }
        }

        #region Settings
        /// <summary>Has to be https, except on this computer or the same network.</summary>
        public static bool TryGetAddress(string? text, out Uri? address)
        {
            return Uri.TryCreate(text?.Trim(), UriKind.Absolute, out address)
                && address.UserInfo.Length == 0
                && (address.Scheme == Uri.UriSchemeHttps || (address.Scheme == Uri.UriSchemeHttp && IsLocal(address)));
        }

        private static bool IsLocal(Uri address)
        {
            if (address.IsLoopback)
                return true;
            if (!IPAddress.TryParse(address.Host, out var ip) || ip.GetAddressBytes() is not { Length: 4 } bytes)
                return false;

            return bytes[0] == 10 || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) || (bytes[0] == 192 && bytes[1] == 168);
        }

        /// <summary>It is sent in a header, which can't have spaces or letters outside of ASCII.</summary>
        public static bool IsValidCode(string code) => code.All(x => x is > ' ' and <= '~');

        /// <summary>Has to be called after the settings are changed. Events which are no longer wanted are forgotten.</summary>
        public void ApplySettings()
        {
            var settings = getSettings();
            var code = settings.Code.Trim();
            var updated = new Choices(TryGetAddress(settings.Address, out var address) ? address : null, IsValidCode(code) ? code : string.Empty, [.. settings.Commanders], [.. settings.Events]);

            lock (dataLock)
            {
                var changed = updated.Address != choices.Address || updated.Code != choices.Code;
                // They were for the other server
                if (updated.Address != choices.Address)
                    waiting.Clear();
                choices = updated;
                settingsVersion++;

                if (!waitingFileRead)
                {
                    waitingFileRead = true;
                    ReadWaitingFile();
                }
                waiting.RemoveAll(x => !updated.Includes(x.Commander, x.Type));

                if (changed)
                {
                    failures = 0;
                    retryAfterUtc = DateTime.MinValue;
                    mostInMessage = MostInMessage;
                }
            }
            DeleteWaitingFile();
        }
        #endregion

        public bool IsWanted(string commander, JournalTypeEnum type) => choices.Includes(commander, type);

        public void Add(EventServerItem item)
        {
            lock (dataLock)
            {
                if (!choices.Includes(item.Commander, item.Type))
                    return;

                if (waiting.Count >= MostWaiting)
                    waiting.RemoveAt(0);
                lastAdded = Environment.TickCount64;
                if (waiting.Count == 0)
                    firstAdded = lastAdded;
                waiting.Add(item);
            }
        }

        /// <summary>Whether there is something to send, and no reason to wait for more to go with it.</summary>
        private bool IsTimeToSend()
        {
            lock (dataLock)
            {
                var now = Environment.TickCount64;
                return waiting.Count > 0
                    && (waiting.Count >= mostInMessage || now - lastAdded >= QuietTime.TotalMilliseconds || now - firstAdded >= LongestHold.TotalMilliseconds);
            }
        }

        #region Sending
        private async Task SendWaitingAsync(CancellationToken ct)
        {
            if (!IsTimeToSend() || DateTime.UtcNow < retryAfterUtc || !await sendLock.WaitAsync(0, CancellationToken.None))
                return;

            try
            {
                while (IsTimeToSend() && await SendNextAsync(ct)) { }
            }
            catch (Exception ex)
            {
                appLog.Error(LogCategory, $"Failed to send events: {ex.Message}", ex);
                retryAfterUtc = DateTime.UtcNow + LongestWait;
            }
            finally
            {
                sendLock.Release();
            }
        }

        /// <returns>False if there is nothing more to send for now.</returns>
        private async Task<bool> SendNextAsync(CancellationToken ct)
        {
            Choices server;
            var batch = new List<EventServerItem>();
            lock (dataLock)
            {
                server = choices;
                if (waiting.Count == 0 || server.Address is null)
                    return false;

                // A message is from one commander, and in the order things happened
                int characters = 0;
                foreach (var item in waiting)
                {
                    if (batch.Count > 0 && (batch.Count >= mostInMessage || characters + item.Json.Length > MostCharacters
                        || item.Commander != batch[0].Commander || item.GameVersion != batch[0].GameVersion))
                        break;
                    batch.Add(item);
                    characters += item.Json.Length;
                }
            }

            var message = CreateMessage(batch[0].Commander, batch[0].GameVersion, false, batch.Select(x => x.Json));
            string problem;
            TimeSpan? wait = null;
            try
            {
                using var response = await PostAsync(server.Address, server.Code, message, ct);
                if (response.IsSuccessStatusCode)
                {
                    Remove(batch);
                    failures = 0;
                    LastSent = message;
                    appLog.Activity(LogCategory, batch.Count == 1 ? "Sent 1 event" : $"Sent {batch.Count} events");
                    SetStatus(Loc.Format($"Last sent at {DateTime.Now:t}"));
                    DeleteWaitingFile();
                    return true;
                }

                var status = (int)response.StatusCode;
                problem = GetProblem(response.StatusCode);

                if (status == 413 && batch.Count > 1)
                {
                    mostInMessage = batch.Count / 2;
                    return true;
                }
                // It will never take these, so don't let them hold up the rest
                if (status is 400 or 413 or 422)
                {
                    Remove(batch);
                    appLog.Error(LogCategory, $"The server rejected {batch.Count} events with HTTP {status}");
                    SetStatus(problem);
                    return true;
                }
                wait = response.Headers.RetryAfter?.Delta ?? (response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow);
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
            {
                // Closing the app
                if (ct.IsCancellationRequested)
                    return false;
                problem = Loc.Get("The server could not be reached");
            }

            // The user has since entered another server, which is not the one that failed
            if (!ReferenceEquals(server, choices) && (server.Address != choices.Address || server.Code != choices.Code))
                return true;

            failures++;
            var delay = TimeSpan.FromSeconds(Math.Min(LongestWait.TotalSeconds, 5 * Math.Pow(2, Math.Min(failures - 1, 10))));
            if (wait > delay)
                delay = wait.Value < TimeSpan.FromHours(1) ? wait.Value : TimeSpan.FromHours(1);
            retryAfterUtc = DateTime.UtcNow + delay;

            if (failures == 1)
                appLog.Error(LogCategory, $"{problem}. The events are kept and will be sent later");
            SetStatus(Loc.Format($"{problem}. Events waiting: {WaitingCount:N0}"));
            return false;
        }

        /// <summary>Sends a message without any events.</summary>
        /// <returns>What to tell the user.</returns>
        public async Task<(bool IsAccepted, string Text)> TestAsync(string commander, string gameVersion)
        {
            var server = choices;
            if (server.Address is null)
                return (false, Loc.Get("Enter an address that starts with https://"));

            try
            {
                using var response = await PostAsync(server.Address, server.Code, CreateMessage(commander, gameVersion, true, []), CancellationToken.None);
                return response.IsSuccessStatusCode ? (true, Loc.Get("The server accepted the test message")) : (false, GetProblem(response.StatusCode));
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
            {
                appLog.Error(LogCategory, $"Test failed: {ex.Message}");
                return (false, Loc.Get("The server could not be reached"));
            }
        }

        private async Task<HttpResponseMessage> PostAsync(Uri address, string code, string message, CancellationToken ct)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, address) { Content = new StringContent(message, Encoding.UTF8, "application/json") };
            if (code.Length > 0)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", code);
            // Only the headers are waited for, as nothing in the reply is used
            return await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }

        private string CreateMessage(string commander, string gameVersion, bool isTest, IEnumerable<string> events)
            => new JObject
            {
                ["App"] = AppName,
                ["AppVersion"] = appVersion,
                ["Commander"] = commander,
                ["GameVersion"] = gameVersion,
                ["Test"] = isTest,
                ["Events"] = new JArray(events.Select(x => new JRaw(x)))
            }.ToString(Formatting.None);

        private static string GetProblem(HttpStatusCode status) => status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => Loc.Get("The server did not accept the code"),
            HttpStatusCode.NotFound => Loc.Get("There is nothing at that address on the server"),
            _ => Loc.Format($"The server returned HTTP {(int)status}")
        };

        private void Remove(List<EventServerItem> sent)
        {
            // By reference, as two events can be the same
            var items = new HashSet<EventServerItem>(sent, ReferenceEqualityComparer.Instance);
            lock (dataLock)
            {
                waiting.RemoveAll(items.Contains);
                // The rest came while those were being sent, or there were too many for one message
                firstAdded = lastAdded;
            }
        }

        private void SetStatus(string status)
        {
            Status = status;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        #endregion

        #region Closing the app
        /// <summary>Sends what it can, and saves the rest for the next time the app is run.</summary>
        public async Task FinishAsync(TimeSpan timeout)
        {
            if (WaitingCount > 0)
            {
                using var cts = new CancellationTokenSource(timeout);
                try
                {
                    // Anything being sent now has to finish first, or it would be saved and sent again
                    await sendLock.WaitAsync(cts.Token);
                    try
                    {
                        while (DateTime.UtcNow >= retryAfterUtc && await SendNextAsync(cts.Token)) { }
                    }
                    finally
                    {
                        sendLock.Release();
                    }
                }
                catch (OperationCanceledException) { }
            }
            SaveWaitingFile();
        }

        private void SaveWaitingFile()
        {
            lock (dataLock)
            {
                if (waiting.Count == 0 || choices.Address is null)
                {
                    DeleteWaitingFile();
                    return;
                }

                try
                {
                    File.WriteAllText(waitingFile, JsonConvert.SerializeObject(new WaitingFile(choices.Address.AbsoluteUri, waiting)));
                    waitingFileWritten = true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    appLog.Error(LogCategory, $"Could not save {waiting.Count} events to send later", ex);
                }
            }
        }

        private void ReadWaitingFile()
        {
            try
            {
                if (!File.Exists(waitingFile))
                    return;

                // Left there until they are sent, in case the app doesn't get to close properly
                waitingFileWritten = true;
                var saved = JsonConvert.DeserializeObject<WaitingFile>(File.ReadAllText(waitingFile));
                if (saved?.Events is not null && saved.Address == choices.Address?.AbsoluteUri)
                    waiting.InsertRange(0, saved.Events);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                appLog.Error(LogCategory, "Could not read the events waiting to be sent", ex);
            }
        }

        private void DeleteWaitingFile()
        {
            lock (dataLock)
            {
                if (!waitingFileWritten || waiting.Count > 0)
                    return;

                try
                {
                    File.Delete(waitingFile);
                    waitingFileWritten = false;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    appLog.Error(LogCategory, "Could not delete the events which have been sent", ex);
                }
            }
        }
        #endregion

        public void Dispose() => timer.Dispose();
    }
}
