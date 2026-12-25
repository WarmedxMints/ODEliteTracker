using EliteJournalReader;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Extensions;
using ODEliteTracker.Localisation;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Events;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;

namespace ODEliteTracker.Services
{
    public class EdsmBody
    {
        public long Id { get; set; }
        public long Id64 { get; set; }
        public string? Name { get; set; }
    }

    public class EdsmBodyResponse
    {
        public string? Name { get; set; }
        public string? Url { get; set; }
        public int? BodyCount { get; set; }
        public IReadOnlyList<EdsmBody>? Bodies { get; set; }
    }

    public class EdsmStar
    {
        public string? Type { get; set; }
        public string? Name { get; set; }
        public bool IsScoopable { get; set; }
    }

    public class EdsmPrimaryStarResponse
    {
        public string? Name { get; set; }
        public EdsmStar? PrimaryStar { get; set; }
    }

    public class EdsmValueResponse
    {
        public int Id { get; set; }
        public long Id64 { get; set; }
        public string? Name { get; set; }
        public string? Url { get; set; }
        public long EstimatedValue { get; set; }
        public long EstimatedValueMapped { get; set; }
        public IReadOnlyCollection<EdsmValuableBody>? ValuableBodies { get; set; }
    }

    public class EdsmValuableBody
    {
        public int BodyId { get; set; }
        public string? BodyName { get; set; }
        public double Distance { get; set; }
        public int ValueMax { get; set; }
    }
    public sealed class EdsmApiService : IDisposable
    {
        private const string JournalEndpoint = "api-journal-v1";
        private const string DiscardEndpoint = "api-journal-v1/discard";
        private const string VerifyEndpoint = "api-commander-v1/get-ranks";
        private const string SoftwareName = "OD Elite Tracker";
        private const string LogCategory = "EDSM";

        private readonly HttpClient _httpClient;
        private readonly AppLogService _appLog;
        private readonly string _softwareVersion;
        private readonly ConcurrentQueue<JObject> _batchQueue = new();
        private readonly SemaphoreSlim _flushLock = new(1, 1);
        private readonly Timer _flushTimer;

        private HashSet<string> _discardedEvents = new(StringComparer.OrdinalIgnoreCase);
        private bool _discardListLoaded;
        private string _gameVersion = string.Empty;
        private string _gameBuild = string.Empty;
        private EdsmGameState _gameState = new();
        private string? _journalCommander;
        private bool _onCrew;
        private bool _isNonMainGame;
        private List<JObject>? _pendingRetry;
        // Goes up on every reset, so an upload still in flight can tell the commander was changed
        private readonly Lock _sessionLock = new();
        private int _sessionId;
        private DateTime _retryAfterUtc = DateTime.MinValue;

        public ODEventHandler<Exception> OnError = new();
        public Action<DateTime>? OnLiveBatchUploaded { get; set; }
        public string CommanderName { get; set; } = string.Empty;
        public string ApiKey { get; set; } = string.Empty;
        public int PendingCount => _batchQueue.Count + (_pendingRetry?.Count ?? 0);
        public bool IsEnabled => !string.IsNullOrWhiteSpace(CommanderName) && !string.IsNullOrWhiteSpace(ApiKey);

        public EdsmApiService(HttpClient httpClient, AppLogService appLog)
        {
            _httpClient = httpClient;
            _appLog = appLog;
            _softwareVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
            _flushTimer = new Timer(_ => _ = FlushAsync(), null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
        }

        public void ResetState()
        {
            lock (_sessionLock)
            {
                ClearPending();
                _gameVersion = string.Empty;
                _gameBuild = string.Empty;
                _gameState = new();
                _journalCommander = null;
                _onCrew = false;
                _isNonMainGame = false;
            }
        }

        /// <summary>Stops uploads, but keeps the game version so they can be turned back on mid-game.</summary>
        public void Disable()
        {
            lock (_sessionLock)
            {
                CommanderName = string.Empty;
                ApiKey = string.Empty;
                ClearPending();
            }
        }

        private void ClearPending()
        {
            _sessionId++;
            _batchQueue.Clear();
            _pendingRetry = null;
            _retryAfterUtc = DateTime.MinValue;
        }

        public async Task EnsureDiscardListLoadedAsync(CancellationToken ct = default)
        {
            if (_discardListLoaded)
                return;

            try
            {
                var list = await _httpClient.GetFromJsonAsync<List<string>>(DiscardEndpoint, ct);
                if (list is { Count: > 0 })
                {
                    _discardedEvents = new HashSet<string>(list, StringComparer.OrdinalIgnoreCase);
                    _discardListLoaded = true;
                }
            }
            catch (Exception ex)
            {
                _appLog.Warn(LogCategory, $"Could not fetch discard list: {ex.Message}");
            }
        }

        /// <summary>Whether EDSM asks not to be sent it.</summary>
        public bool IsDiscarded(string eventName) => _discardedEvents.Contains(eventName);

        public void ProcessJournalEvent(JObject rawEvent, bool isLive)
        {
            var eventName = rawEvent.Value<string>("event");
            if (string.IsNullOrEmpty(eventName))
                return;

            if (eventName is "Fileheader" or "LoadGame")
            {
                var ver = rawEvent.Value<string>("gameversion");
                var build = rawEvent.Value<string>("build");
                if (!string.IsNullOrEmpty(ver)) _gameVersion = ver;
                if (!string.IsNullOrEmpty(build)) _gameBuild = build;
            }

            if (eventName is "LoadGame")
                _journalCommander = rawEvent.Value<string>("Commander");

            _onCrew = JournalUploadRules.IsOnCrew(rawEvent, _onCrew, _journalCommander);
            _isNonMainGame = IsNonMainGame(rawEvent, _isNonMainGame);
            if (!_isNonMainGame)
                _gameState.Update(rawEvent, _onCrew);

            if (!isLive || !IsEnabled || _onCrew || _isNonMainGame || !JournalUploadRules.IsLiveGameVersion(_gameVersion))
                return;

            if (_discardedEvents.Contains(eventName))
                return;

            _batchQueue.Enqueue(_gameState.AddTo(rawEvent));
        }

        /// <summary>Arena matches are not in the galaxy, so nothing from them is sent.</summary>
        private static bool IsNonMainGame(JObject raw, bool current)
            => raw.Value<string>("event") == "GameModeChange"
                ? raw.Value<string>("GameMode") is { Length: > 0 } mode && !mode.Equals("MainGame", StringComparison.OrdinalIgnoreCase)
                : current;

        private static bool TryGetEventTimestamp(JObject evt, out DateTime utc)
        {
            utc = DateTime.MinValue;
            var token = evt["timestamp"];
            if (token is null)
                return false;

            if (token.Type == JTokenType.Date)
            {
                utc = token.Value<DateTime>().ToUniversalTime();
                return true;
            }

            if (token.Type == JTokenType.String
                && DateTime.TryParse(token.Value<string>(), System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed))
            {
                utc = parsed;
                return true;
            }

            return false;
        }

        public async Task FlushAsync(TimeSpan? timeout = null)
        {
            if ((_batchQueue.IsEmpty && _pendingRetry is null) || !IsEnabled || string.IsNullOrEmpty(_gameVersion))
                return;

            if (DateTime.UtcNow < _retryAfterUtc)
                return;

            using var cts = timeout.HasValue ? new CancellationTokenSource(timeout.Value) : new CancellationTokenSource();

            if (!await _flushLock.WaitAsync(0, cts.Token))
                return;

            var batch = new List<JObject>();
            bool handled = false;
            int sessionId = 0;

            try
            {
                await EnsureDiscardListLoadedAsync(cts.Token);

                string commanderName, apiKey, gameVersion, gameBuild;

                // Take the events and the account they belong to together
                lock (_sessionLock)
                {
                    sessionId = _sessionId;
                    commanderName = CommanderName;
                    apiKey = ApiKey;
                    gameVersion = _gameVersion;
                    gameBuild = _gameBuild;

                    // Events from a failed upload go first so ordering is preserved
                    if (_pendingRetry is { } retry)
                    {
                        batch.AddRange(retry);
                        _pendingRetry = null;
                    }

                    while (batch.Count < 100 && _batchQueue.TryDequeue(out var evt))
                    {
                        var name = evt.Value<string>("event");
                        if (!string.IsNullOrEmpty(name) && !_discardedEvents.Contains(name))
                            batch.Add(evt);
                    }
                }

                if (batch.Count == 0)
                {
                    handled = true;
                    return;
                }

                DateTime newestTimestamp = DateTime.MinValue;
                var batchArray = new JArray();
                foreach (var evt in batch)
                {
                    batchArray.Add(evt.DeepClone());
                    if (TryGetEventTimestamp(evt, out var ts) && ts > newestTimestamp)
                        newestTimestamp = ts;
                }

                var form = new Dictionary<string, string>
                {
                    ["commanderName"] = commanderName,
                    ["apiKey"] = apiKey,
                    ["fromSoftware"] = SoftwareName,
                    ["fromSoftwareVersion"] = _softwareVersion,
                    ["fromGameVersion"] = gameVersion,
                    ["fromGameBuild"] = gameBuild,
                    ["message"] = batchArray.ToString(Formatting.None)
                };

                using var content = new FormUrlEncodedContent(form);
                using var response = await _httpClient.PostAsync(JournalEndpoint, content, cts.Token);

                if (!response.IsSuccessStatusCode)
                {
                    int status = (int)response.StatusCode;
                    Services.DebugUploadLog.Write("edsm", batchArray, $"HTTP {status}");
                    _appLog.Error(LogCategory, $"Upload failed with HTTP {status}");

                    // Server side / rate limit problems are worth retrying, client errors are not
                    if (status >= 500 || status == 429)
                        ScheduleRetry(batch, sessionId);

                    handled = true;
                    return;
                }

                handled = true;

                var responseJson = await response.Content.ReadAsStringAsync(cts.Token);
                var result = JObject.Parse(responseJson);
                int msgNum = result["msgnum"].GetInt() ?? 0;
                string msg = result.Value<string>("msg") ?? "Unknown EDSM response";
                // Each event has its own result too
                var eventResults = (result["events"] as JArray)?.Select(x => $"{x["msgnum"]}") ?? [];
                Services.DebugUploadLog.Write("edsm", batchArray, $"{msgNum} {msg} [{string.Join(", ", eventResults)}]");

                if (msgNum == 100)
                {
                    var activityMessge = batch.Count == 1 ? "Sent 1 event" : $"Sent {batch.Count} events";
                    _appLog.Activity(LogCategory, activityMessge);
                    if (newestTimestamp > DateTime.MinValue && IsCurrentSession(sessionId))
                    {
                        OnLiveBatchUploaded?.Invoke(newestTimestamp);
                    }
                }
                else
                {
                    _appLog.Error(LogCategory, $"Upload rejected ({msgNum}): {msg}");
                }
            }
            catch (OperationCanceledException)
            {
                // Expected during shutdown timeout
                if (!handled)
                    ScheduleRetry(batch, sessionId);
            }
            catch (Exception ex)
            {
                OnError.Invoke(this, ex);
                _appLog.Error(LogCategory, $"Upload error: {ex.Message}", ex);
                if (!handled)
                    ScheduleRetry(batch, sessionId);
            }
            finally
            {
                _flushLock.Release();
            }
        }

        private bool IsCurrentSession(int sessionId)
        {
            lock (_sessionLock)
                return _sessionId == sessionId;
        }

        private void ScheduleRetry(List<JObject> batch, int sessionId)
        {
            if (batch.Count == 0)
                return;

            lock (_sessionLock)
            {
                // The commander was changed, the history sync sends these the next time they are selected
                if (_sessionId != sessionId)
                    return;

                _pendingRetry = batch;
                _retryAfterUtc = DateTime.UtcNow.AddSeconds(30);
            }
        }

        /// <param name="sentUntilUtc">What is before this is only read for where the commander is, and in what.</param>
        /// <returns>False if it stopped before the end.</returns>
        public async Task<bool> StreamAndUploadHistoryAsync(Func<Func<JournalEntry, Task>, Task> streamSource, DateTime sentUntilUtc, Action<DateTime>? onBatchSynced = null, CancellationToken ct = default)
        {
            if (!IsEnabled)
                return false;

            await EnsureDiscardListLoadedAsync(ct);

            var currentBatch = new JArray();
            string batchGameVersion = _gameVersion;
            string batchGameBuild = _gameBuild;
            DateTime newestInBatch = DateTime.MinValue;
            int totalUploaded = 0;
            var gameState = new EdsmGameState();
            string? journalCommander = null;
            bool onCrew = false;
            bool isNonMainGame = false;

            async Task FlushCurrentBatchAsync()
            {
                if (currentBatch.Count == 0)
                    return;

                if (!await PostHistoryBatchAsync(currentBatch, batchGameVersion, batchGameBuild, ct))
                    throw new InvalidOperationException("EDSM batch upload failed; aborting remaining history sync.");

                totalUploaded += currentBatch.Count;
                currentBatch.Clear();

                onBatchSynced?.Invoke(newestInBatch);
                var eventsText = totalUploaded == 1 ? "event" : "events";
                _appLog.Activity(LogCategory, $"Synced {totalUploaded:N0} historical {eventsText}");

                await Task.Delay(1000, ct);
            }

            try
            {
                await streamSource(async entry =>
                {
                    ct.ThrowIfCancellationRequested();

                    if (entry.OriginalEvent is null)
                        return;

                    var raw = entry.OriginalEvent;
                    var eventName = raw.Value<string>("event");
                    if (string.IsNullOrEmpty(eventName))
                        return;

                    if (eventName is "Fileheader" or "LoadGame")
                    {
                        var ver = raw.Value<string>("gameversion");
                        var build = raw.Value<string>("build");

                        if (!string.IsNullOrEmpty(ver) && ver != batchGameVersion && currentBatch.Count > 0)
                        {
                            await FlushCurrentBatchAsync();
                        }

                        if (!string.IsNullOrEmpty(ver)) batchGameVersion = ver;
                        if (!string.IsNullOrEmpty(build)) batchGameBuild = build;
                    }

                    if (eventName is "LoadGame")
                        journalCommander = raw.Value<string>("Commander");

                    onCrew = JournalUploadRules.IsOnCrew(raw, onCrew, journalCommander);
                    isNonMainGame = IsNonMainGame(raw, isNonMainGame);
                    if (!isNonMainGame)
                        gameState.Update(raw, onCrew);

                    if (entry.TimeStamp <= sentUntilUtc)
                        return;

                    if (onCrew || isNonMainGame || string.IsNullOrEmpty(batchGameVersion) || !JournalUploadRules.IsLiveGameVersion(batchGameVersion))
                        return;

                    if (_discardedEvents.Contains(eventName))
                        return;

                    currentBatch.Add(gameState.AddTo(raw));
                    if (entry.TimeStamp > newestInBatch)
                        newestInBatch = entry.TimeStamp;

                    if (currentBatch.Count >= 100)
                    {
                        await FlushCurrentBatchAsync();
                    }
                });

                await FlushCurrentBatchAsync();
            }
            catch (InvalidOperationException)
            {
                // Stopped early due to API error/rate limit; watermark already saved up to last good batch
                return false;
            }

            return true;
        }

        private async Task<bool> PostHistoryBatchAsync(JArray batch, string gameVersion, string gameBuild, CancellationToken ct)
        {
            if (batch.Count == 0 || !IsEnabled || string.IsNullOrEmpty(gameVersion))
                return false;
            try
            {
                var form = new Dictionary<string, string>
                {
                    ["commanderName"] = CommanderName,
                    ["apiKey"] = ApiKey,
                    ["fromSoftware"] = SoftwareName,
                    ["fromSoftwareVersion"] = _softwareVersion,
                    ["fromGameVersion"] = gameVersion,
                    ["fromGameBuild"] = gameBuild,
                    ["message"] = batch.ToString(Formatting.None)
                };

                using var content = new FormUrlEncodedContent(form);
                using var response = await _httpClient.PostAsync(JournalEndpoint, content, ct);

                if (!response.IsSuccessStatusCode)
                {
                    _appLog.Error(LogCategory, $"History sync failed with HTTP {(int)response.StatusCode}");
                    return false;
                }

                if (response.Headers.TryGetValues("X-Rate-Limit-Remaining", out var remValues)
                    && int.TryParse(remValues.FirstOrDefault(), out int remaining)
                    && remaining <= 5
                    && response.Headers.TryGetValues("X-Rate-Limit-Reset", out var resetValues)
                    && int.TryParse(resetValues.FirstOrDefault(), out int resetSeconds)
                    && resetSeconds > 0)
                {
                    int waitSeconds = Math.Min(resetSeconds + 1, 60);
                    _appLog.Warn(LogCategory, $"Rate limit low, waiting {waitSeconds}s...");
                    await Task.Delay(TimeSpan.FromSeconds(waitSeconds), ct);
                }

                var responseJson = await response.Content.ReadAsStringAsync(ct);
                var result = JObject.Parse(responseJson);
                int msgNum = result["msgnum"].GetInt() ?? 0;
                string msg = result.Value<string>("msg") ?? "Unknown EDSM response";

                if (msgNum == 100)
                    return true;

                _appLog.Error(LogCategory, $"History sync rejected ({msgNum}): {msg}");
                return false;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                OnError.Invoke(this, ex);
                _appLog.Error(LogCategory, $"History sync error: {ex.Message}", ex);
                return false;
            }
        }

        public async Task<(bool IsValid, string Message)> VerifyCredentialsAsync(string commanderName, string apiKey, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(commanderName))
                return (false, Loc.Get("EDSM Commander Name is required."));

            if (string.IsNullOrWhiteSpace(apiKey))
                return (false, Loc.Get("EDSM API Key is required."));

            try
            {
                var form = new Dictionary<string, string>
                {
                    ["commanderName"] = commanderName.Trim(),
                    ["apiKey"] = apiKey.Trim()
                };

                using var content = new FormUrlEncodedContent(form);
                using var response = await _httpClient.PostAsync(VerifyEndpoint, content, ct);

                if (!response.IsSuccessStatusCode)
                {
                    var httpMsg = Loc.Format($"EDSM returned HTTP {(int)response.StatusCode}.");
                    _appLog.Error(LogCategory, httpMsg);
                    return (false, httpMsg);
                }

                var json = await response.Content.ReadAsStringAsync(ct);
                var result = JObject.Parse(json);
                int msgNum = result["msgnum"].GetInt() ?? 0;
                string msg = result.Value<string>("msg") ?? Loc.Get("Unknown response from EDSM.");

                if (msgNum is 100 or 207)
                {
                    _appLog.Info(LogCategory, $"Credentials verified for {commanderName.Trim()}.");
                    return (true, Loc.Get("EDSM credentials verified."));
                }

                _appLog.Warn(LogCategory, $"Credential verification failed ({msgNum}): {msg}");
                return (false, msg);
            }
            catch (OperationCanceledException)
            {
                return (false, Loc.Get("Verification timed out."));
            }
            catch (Exception ex)
            {
                _appLog.Error(LogCategory, $"Could not reach EDSM: {ex.Message}", ex);
                return (false, Loc.Format($"Could not reach EDSM: {ex.Message}"));
            }
        }

        #region System Lookup Methods
        public async Task<string?> GetSystemUrlAsync(ulong address)
        {
            var content = await _httpClient.GetFromJsonAsync<EdsmBodyResponse>($"api-system-v1/bodies?systemId64={address}").ConfigureAwait(true);

            if (content?.Url is null)
                return null;
            return content.Url.Replace("&", "^&");
        }

        public async Task<Tuple<int, int>> GetBodyCountAsync(long address)
        {
            try
            {
                var bodyCount = -1;
                var bodiesCount = -1;
                var content = await _httpClient.GetFromJsonAsync<EdsmBodyResponse>($"api-system-v1/bodies?systemId64={address}").ConfigureAwait(true);

                if (content?.BodyCount is not null)
                {
                    bodyCount = (int)content.BodyCount;
                }

                if (content?.Bodies is not null)
                {
                    bodiesCount = content.Bodies.Count;
                }
                return Tuple.Create(bodyCount, bodiesCount);
            }
            catch (Exception ex)
            {
                OnError?.Invoke(this, ex);
                return Tuple.Create(-1, -1);
            }
        }

        public async Task<StarType> GetPrimaryStarClassAsync(string systemName)
        {
            try
            {
                var content = await _httpClient.GetFromJsonAsync<EdsmPrimaryStarResponse>($"api-v1/system?systemName={System.Web.HttpUtility.UrlEncode(systemName)}&showPrimaryStar=1").ConfigureAwait(true);

                if (string.IsNullOrEmpty(content?.PrimaryStar?.Type))
                {
                    return StarType.Unknown;
                }

                var ret = ODMVVM.Helpers.EnumHelpers.GetEnumValueFromDescription<StarType>(content.PrimaryStar.Type);

                if (ret != StarType.Unknown)
                    return ret;

                string[] sClass = content.PrimaryStar.Type.Split(' ');

                if (Enum.TryParse(sClass[0], out StarType result))
                {
                    return result;
                }
                return StarType.Unknown;
            }
            catch (System.Text.Json.JsonException ex)
            {
                OnError?.Invoke(this, ex);
                return StarType.Unknown;
            }
            catch (Exception ex)
            {
                OnError?.Invoke(this, ex);
                return StarType.Unknown;
            }
        }

        public async Task<StarType> GetPrimaryStarClass(string systemName)
        {
            var content = await _httpClient.GetFromJsonAsync<EdsmPrimaryStarResponse>($"api-v1/system?systemName={System.Web.HttpUtility.UrlEncode(systemName)}&showPrimaryStar=1").ConfigureAwait(true);

            if (string.IsNullOrEmpty(content?.PrimaryStar?.Type))
            {
                return StarType.Unknown;
            }

            string[] sClass = content.PrimaryStar.Type.Split(' ');

            if (Enum.TryParse(sClass[0], out StarType result))
            {
                return result;
            }
            return StarType.Unknown;
        }

        public async Task<EdsmValueResponse?> GetSystemValueAsync(string systemName)
        {
            var content = await _httpClient.GetFromJsonAsync<EdsmValueResponse>($"api-system-v1/estimated-value?systemName={System.Web.HttpUtility.UrlEncode(systemName)}").ConfigureAwait(true);

            if (string.IsNullOrEmpty(content?.Name))
                return null;

            return content;
        }
        #endregion
        public void Dispose()
        {
            _flushTimer.Dispose();
            _flushLock.Dispose();
        }
    }
}