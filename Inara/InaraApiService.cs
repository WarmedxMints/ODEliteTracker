using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Extensions;
using ODEliteTracker.Localisation;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Reflection;
using System.Text;

namespace ODEliteTracker.Inara
{
    public sealed record InaraEventItem(
        string EventName,
        DateTime EventTimestampUtc,
        JObject EventData);

    public sealed class InaraApiService : IDisposable
    {
        private const string SoftwareName = "OD Elite Tracker";
        private const string LogCategory = "Inara";
        private volatile bool _isHistoricalSyncActive;
        private string CurrentCommanderKey =>
            !string.IsNullOrWhiteSpace(CommanderFrontierId) ? CommanderFrontierId : CommanderName;

        private DateTime? GetRateLimitUntilUtc()
        {
            var key = CurrentCommanderKey;
            if (string.IsNullOrWhiteSpace(key))
                return null;

            if (settings.InaraRateLimitsUtc.TryGetValue(key, out var limit))
            {
                if (DateTime.UtcNow < limit)
                    return limit;

                // Thread-safe removal of expired timestamp
                settings.InaraRateLimitsUtc.TryRemove(key, out _);
            }

            return null;
        }

        private bool IsRateLimited => GetRateLimitUntilUtc().HasValue;

        private bool TryHandleRateLimit(int statusCode, string statusText, string commanderKey, string commanderName)
        {
            if (statusCode == 400 &&
                    (statusText.Contains("too much requests", StringComparison.OrdinalIgnoreCase) ||
                     statusText.Contains("too many requests", StringComparison.OrdinalIgnoreCase) ||
                     statusText.Contains("temporarily revoked", StringComparison.OrdinalIgnoreCase)))
            {
                if (!string.IsNullOrWhiteSpace(commanderKey))
                {
                    var nextAllowed = DateTime.UtcNow.AddMinutes(61);
                    var updated = settings.InaraRateLimitsUtc.AddOrUpdate(
                        commanderKey,
                        nextAllowed,
                        (_, existing) => nextAllowed > existing ? nextAllowed : existing);

                    if (updated == nextAllowed)
                    {
                        _appLog.Warn(LogCategory, $"Inara rate limit hit for {commanderName} ({statusText}). Pausing uploads until {nextAllowed:HH:mm:ss} UTC.");
                    }
                }
                return true;
            }
            return false;
        }
        private readonly HttpClient _httpClient;
        private readonly AppLogService _appLog;
        private readonly SettingsStore settings;
        private readonly string _softwareVersion;
        private readonly ConcurrentQueue<InaraEventItem> _batchQueue = new();
        private readonly SemaphoreSlim _flushLock = new(1, 1);
        private readonly Timer _flushTimer;
        private List<InaraEventItem>? _pendingRetry;
        // Goes up on every reset, so an upload still in flight can tell the commander was changed
        private readonly Lock _sessionLock = new();
        private int _sessionId;

        public string CommanderName { get; set; } = string.Empty;
        public string CommanderFrontierId { get; set; } = string.Empty;
        public string ApiKey { get; set; } = string.Empty;
        public bool IsBeingDeveloped { get; set; } = false;
        public int PendingCount => _batchQueue.Count + (_pendingRetry?.Count ?? 0);
        public bool IsEnabled => !string.IsNullOrWhiteSpace(CommanderName) && !string.IsNullOrWhiteSpace(ApiKey);

        public Action<DateTime>? OnLiveBatchUploaded { get; set; }

        public InaraApiService(HttpClient httpClient, AppLogService appLog, SettingsStore settings)
        {
            _httpClient = httpClient;
            _appLog = appLog;
            this.settings = settings;
            _softwareVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";

            // Inara recommends batching events every ~30-60 seconds
            _flushTimer = new Timer(_ => _ = FlushAsync(), null, TimeSpan.FromSeconds(50), TimeSpan.FromSeconds(50));
        }

        public void ResetState()
        {
            lock (_sessionLock)
            {
                _sessionId++;
                _batchQueue.Clear();
                _pendingRetry = null;
                CommanderFrontierId = string.Empty;
            }
        }

        public void EnqueueEvent(string eventName, DateTime eventTimestampUtc, JObject eventData)
        {
            if (!IsEnabled || string.IsNullOrWhiteSpace(eventName))
                return;

            _batchQueue.Enqueue(new InaraEventItem(
                eventName,
                eventTimestampUtc.ToUniversalTime(),
                (JObject)eventData.DeepClone()));
        }

        public async Task FlushAsync(TimeSpan? timeout = null)
        {
            if ((_batchQueue.IsEmpty && _pendingRetry is null) || !IsEnabled || IsRateLimited || _isHistoricalSyncActive)
                return;

            using var cts = timeout.HasValue ? new CancellationTokenSource(timeout.Value) : null;
            var ct = cts?.Token ?? CancellationToken.None;

            if (!await _flushLock.WaitAsync(0, ct))
                return;

            var batch = new List<InaraEventItem>();
            bool handled = false;
            string startCommanderKey = CurrentCommanderKey;
            int sessionId = 0;

            try
            {
                // Double-check inside the lock in case historical sync just tripped the limit
                if (IsRateLimited || _isHistoricalSyncActive)
                    return;

                string requestCommanderKey, requestCommanderName, requestApiKey, requestFrontierId;

                // Take the events and the account they belong to together
                lock (_sessionLock)
                {
                    sessionId = _sessionId;
                    requestCommanderKey = CurrentCommanderKey;
                    requestCommanderName = CommanderName;
                    requestApiKey = ApiKey;
                    requestFrontierId = CommanderFrontierId;

                    // Events from a failed upload go first so ordering is preserved
                    if (_pendingRetry is { } retry)
                    {
                        batch.AddRange(retry);
                        _pendingRetry = null;
                    }

                    while (batch.Count < 100 && _batchQueue.TryDequeue(out var item))
                    {
                        batch.Add(item);
                    }
                }

                if (batch.Count == 0)
                {
                    handled = true;
                    return;
                }

                var eventsArray = new JArray();
                DateTime newestTimestamp = DateTime.MinValue;

                foreach (var item in batch)
                {
                    if (item.EventTimestampUtc > newestTimestamp)
                        newestTimestamp = item.EventTimestampUtc;

                    JToken eventData = item.EventData.Count == 1 && item.EventData["items"] is JArray arr
                        ? arr
                        : item.EventData;

                    eventsArray.Add(new JObject
                    {
                        ["eventName"] = item.EventName,
                        ["eventTimestamp"] = item.EventTimestampUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
                        ["eventData"] = eventData.DeepClone()
                    });
                }

                var payload = BuildEnvelope(requestCommanderName, requestApiKey, requestFrontierId, eventsArray);
                using var content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
                using var response = await _httpClient.PostAsync(string.Empty, content, ct);

                var json = await response.Content.ReadAsStringAsync(ct);
                handled = true;

                JObject? result = null;
                try { result = JObject.Parse(json); } catch { /* Non-JSON error body */ }

                int headerStatus = result?["header"]?["eventStatus"]?.Value<int>() ?? (int)response.StatusCode;
                string headerText = result?["header"]?["eventStatusText"]?.Value<string>() ?? response.ReasonPhrase ?? string.Empty;
                var eventStatuses = (result?["events"] as JArray)?.Select(x => $"{x["eventStatus"]} {x["eventStatusText"]}".Trim()) ?? [];
                DebugUploadLog.Write("inara", eventsArray, $"{headerStatus} {headerText} [{string.Join(", ", eventStatuses)}]");

                // If rate-limited, hold the events so they upload once the hour passes
                if (TryHandleRateLimit(headerStatus, headerText, requestCommanderKey, requestCommanderName))
                {
                    // Only keep them if the user hasn't switched commanders while the request was in flight
                    HoldForRetry(batch, requestCommanderKey, sessionId);
                    return;
                }

                // Server side failure, try again on the next flush
                if ((int)response.StatusCode >= 500)
                {
                    _appLog.Error(LogCategory, $"Upload failed with HTTP {(int)response.StatusCode}");
                    HoldForRetry(batch, requestCommanderKey, sessionId);
                    return;
                }

                if (!response.IsSuccessStatusCode || headerStatus >= 400)
                {
                    _appLog.Error(LogCategory, $"Header rejected ({headerStatus}): {headerText}");
                    return;
                }

                int succeeded = 0;
                if (result?["events"] is JArray eventResults)
                {
                    for (int i = 0; i < eventResults.Count; i++)
                    {
                        var evRes = eventResults[i];
                        int evStatus = evRes["eventStatus"].GetInt() ?? 200;
                        string evText = evRes["eventStatusText"]?.Value<string>() ?? string.Empty;
                        string evName = i < batch.Count ? batch[i].EventName : $"Event[{i}]";
                        if (evStatus == 200)
                        {
                            succeeded++;
                        }
                        else if (evStatus == 202)
                        {
                            succeeded++;
                            if (IsBeingDeveloped)
                            {
                                _appLog.Warn(LogCategory, $"{evName} warning (202): {evText}");
                            }
                        }
                        else if (evStatus == 400 && evText.Contains("Unable to erase the ship loadout", StringComparison.OrdinalIgnoreCase))
                        {
                            if (IsBeingDeveloped)
                            {
                                string extra = i < batch.Count && batch[i].EventData["shipType"] != null
                                    ? $" (shipType: {batch[i].EventData["shipType"]})"
                                    : string.Empty;
                                _appLog.Warn(LogCategory, $"{evName} ignored ({evStatus}): {evText}{extra}");
                            }
                        }
                        else
                        {
                            string extra = i < batch.Count && batch[i].EventData["shipType"] != null
                                ? $" (shipType: {batch[i].EventData["shipType"]})"
                                : string.Empty;
                            _appLog.Warn(LogCategory, $"{evName} rejected ({evStatus}): {evText}{extra}");
                        }
                    }
                }

                if (succeeded > 0)
                {
                    var eventString = succeeded == 1 ? "event" : "events";
                    _appLog.Activity(LogCategory, $"Uploaded {succeeded} {eventString}");
                    if (newestTimestamp > DateTime.MinValue && IsCurrentSession(sessionId))
                    {
                        OnLiveBatchUploaded?.Invoke(newestTimestamp);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Expected on shutdown timeout
                if (!handled)
                    HoldForRetry(batch, startCommanderKey, sessionId);
            }
            catch (Exception ex)
            {
                _appLog.Error(LogCategory, $"Upload error: {ex.Message}", ex);
                if (!handled)
                    HoldForRetry(batch, startCommanderKey, sessionId);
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

        private void HoldForRetry(List<InaraEventItem> batch, string commanderKey, int sessionId)
        {
            if (batch.Count == 0)
                return;

            lock (_sessionLock)
            {
                // The commander was changed, the history sync sends these the next time they are selected
                if (_sessionId != sessionId
                    || !string.Equals(CurrentCommanderKey, commanderKey, StringComparison.OrdinalIgnoreCase))
                    return;

                _pendingRetry = batch;
            }
        }

        public async Task<(bool IsValid, string Message)> VerifyCredentialsAsync(
            string commanderName,
            string apiKey,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(commanderName))
                return (false, Loc.Get("Inara Commander Name is required."));

            if (string.IsNullOrWhiteSpace(apiKey))
                return (false, Loc.Get("Inara API Key is required."));

            try
            {
                var trimmedName = commanderName.Trim();
                var trimmedKey = apiKey.Trim();

                var events = new JArray
                {
                    new JObject
                    {
                        ["eventName"] = "getCommanderProfile",
                        ["eventTimestamp"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
                        ["eventData"] = new JObject
                        {
                            ["searchName"] = trimmedName
                        }
                    }
                };

                var payload = BuildEnvelope(trimmedName, trimmedKey, string.Empty, events);
                using var content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
                using var response = await _httpClient.PostAsync(string.Empty, content, ct);

                if (!response.IsSuccessStatusCode)
                {
                    var httpMsg = Loc.Format($"Inara returned HTTP {(int)response.StatusCode}.");
                    _appLog.Error(LogCategory, httpMsg);
                    return (false, httpMsg);
                }

                var json = await response.Content.ReadAsStringAsync(ct);
                var result = JObject.Parse(json);

                int headerStatus = result["header"]?["eventStatus"].GetInt() ?? 200;
                string headerText = result["header"]?["eventStatusText"]?.Value<string>() ?? Loc.Get("Unknown Inara response.");

                if (headerStatus is 200 or 202)
                {
                    _appLog.Info(LogCategory, $"Credentials verified for {trimmedName}.");
                    return (true, Loc.Get("Inara credentials verified."));
                }

                _appLog.Warn(LogCategory, $"Credential verification failed ({headerStatus}): {headerText}");
                return (false, headerText);
            }
            catch (OperationCanceledException)
            {
                return (false, Loc.Get("Verification timed out."));
            }
            catch (Exception ex)
            {
                _appLog.Error(LogCategory, $"Could not reach Inara: {ex.Message}", ex);
                return (false, Loc.Format($"Could not reach Inara: {ex.Message}"));
            }
        }

        private JObject BuildEnvelope(string commanderName, string apiKey, string frontierId, JArray events)
        {
            var header = new JObject
            {
                ["appName"] = SoftwareName,
                ["appVersion"] = _softwareVersion,
                ["isBeingDeveloped"] = IsBeingDeveloped,
                ["APIkey"] = apiKey.Trim(),
                ["commanderName"] = commanderName.Trim()
            };

            if (!string.IsNullOrWhiteSpace(frontierId))
            {
                header["commanderFrontierID"] = frontierId.Trim();
            }

            return new JObject
            {
                ["header"] = header,
                ["events"] = events
            };
        }

        public async Task<DateTime?> UploadHistoricalBatchAsync(List<InaraEventItem> events, CancellationToken ct = default, Action<DateTime>? onChunkConfirmed = null)
        {
            if (!IsEnabled || events.Count == 0)
                return null;

            DateTime? latestConfirmedUtc = null;
            _appLog.Activity(LogCategory, $"Starting History Upload of {events.Count:N0} events");

            try
            {
                _isHistoricalSyncActive = true;
                int rateLimitRetries = 0;
                const int maxRateLimitRetries = 3;

                // Inara accepts up to 100 events per request; space multi-batch syncs by 30s for rate limits
                for (int offset = 0; offset < events.Count; offset += 100)
                {
                    ct.ThrowIfCancellationRequested();

                    var limit = GetRateLimitUntilUtc();
                    if (limit.HasValue)
                    {
                        var remainingCooldown = limit.Value - DateTime.UtcNow;
                        _appLog.Warn(LogCategory, $"Inara API rate-limited for {CommanderName}. Waiting {remainingCooldown:hh\\:mm\\:ss} before resuming");
                        await Task.Delay(remainingCooldown, ct);
                    }
                    else if (offset > 0)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(40), ct);
                    }

                    var chunk = events.Skip(offset).Take(100).ToList();
                    var eventsArray = new JArray();
                    DateTime chunkNewest = DateTime.MinValue;

                    foreach (var item in chunk) // (use 'chunk' in UploadHistoricalBatchAsync)
                    {
                        if (item.EventTimestampUtc > chunkNewest)
                            chunkNewest = item.EventTimestampUtc;

                        JToken eventData = item.EventData.Count == 1 && item.EventData["items"] is JArray arr
                            ? arr
                            : item.EventData;

                        eventsArray.Add(new JObject
                        {
                            ["eventName"] = item.EventName,
                            ["eventTimestamp"] = item.EventTimestampUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
                            ["eventData"] = eventData
                        });
                    }
                    string requestCommanderKey = CurrentCommanderKey;
                    string requestCommanderName = CommanderName;
                    string requestApiKey = ApiKey;
                    string requestFrontierId = CommanderFrontierId;

                    var payload = BuildEnvelope(requestCommanderName, requestApiKey, requestFrontierId, eventsArray);
                    using var content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");

                    HttpResponseMessage response;
                    await _flushLock.WaitAsync(ct);
                    try
                    {
                        response = await _httpClient.PostAsync(string.Empty, content, ct);
                    }
                    finally
                    {
                        _flushLock.Release();
                    }

                    using (response)
                    {
                        var json = await response.Content.ReadAsStringAsync(ct);
                        JObject? result = null;
                        try { result = JObject.Parse(json); } catch { /* Non-JSON error body */ }
                        int headerStatus = result?["header"]?["eventStatus"]?.Value<int>() ?? (int)response.StatusCode;
                        string headerText = result?["header"]?["eventStatusText"]?.Value<string>() ?? response.ReasonPhrase ?? "Rejected";

                        if (TryHandleRateLimit(headerStatus, headerText, requestCommanderKey, requestCommanderName))
                        {
                            // Only re-queue if the user hasn't switched commanders while the request was in flight
                            if (!string.Equals(CurrentCommanderKey, requestCommanderKey, StringComparison.OrdinalIgnoreCase))
                            {
                                break;
                            }
                            if (++rateLimitRetries > maxRateLimitRetries)
                            {
                                _appLog.Error(LogCategory, "Aborting history sync after exceeding max rate-limit retries.");
                                break;
                            }
                            offset -= 100; // Rewind to retry the exact same chunk
                            continue;
                        }

                        rateLimitRetries = 0; // Reset on successful request

                        if (!response.IsSuccessStatusCode || headerStatus >= 400)
                        {
                            _appLog.Error(LogCategory, $"History sync rejected ({headerStatus}): {headerText}");
                            break;
                        }

                        int succeeded = 0;
                        if (result?["events"] is JArray eventResults)
                        {
                            for (int i = 0; i < eventResults.Count; i++)
                            {
                                int evStatus = eventResults[i]["eventStatus"].GetInt() ?? 200;
                                string evText = eventResults[i]["eventStatusText"]?.Value<string>() ?? string.Empty;
                                if (evStatus == 200)
                                {
                                    succeeded++;
                                }
                                else if (evStatus == 202)
                                {
                                    succeeded++;
                                    if (IsBeingDeveloped)
                                    {
                                        string evName = i < chunk.Count ? chunk[i].EventName : $"Event[{i}]";
                                        _appLog.Warn(LogCategory, $"History {evName} warning (202): {evText}");
                                    }
                                }
                                else if (evStatus == 400 && evText.Contains("Unable to erase the ship loadout", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (IsBeingDeveloped)
                                    {
                                        string evName = i < chunk.Count ? chunk[i].EventName : $"Event[{i}]";
                                        string extra = i < chunk.Count && chunk[i].EventData["shipType"] != null
                                            ? $" (shipType: {chunk[i].EventData["shipType"]})"
                                            : string.Empty;
                                        _appLog.Warn(LogCategory, $"History {evName} ignored ({evStatus}): {evText}{extra}");
                                    }
                                }
                                else
                                {
                                    string evName = i < chunk.Count ? chunk[i].EventName : $"Event[{i}]";
                                    string extra = i < chunk.Count && chunk[i].EventData["shipType"] != null
                                        ? $" (shipType: {chunk[i].EventData["shipType"]})"
                                        : string.Empty;
                                    _appLog.Warn(LogCategory, $"History {evName} rejected ({evStatus}): {evText}{extra}");
                                }
                            }
                        }

                        if (succeeded > 0)
                        {
                            var eventsText = succeeded == 1 ? "event" : "events";
                            _appLog.Activity(LogCategory, $"Synced {succeeded} historical {eventsText}");
                            if (chunkNewest > DateTime.MinValue)
                            {
                                latestConfirmedUtc = chunkNewest;
                                onChunkConfirmed?.Invoke(chunkNewest);
                            }
                        }
                    }
                }
                _appLog.Activity(LogCategory, $"Finished History Upload of {events.Count:N0} events");
            }
            catch (OperationCanceledException)
            {
                _appLog.Warn(LogCategory, "History upload was cancelled before completion.");
            }
            finally
            {
                _isHistoricalSyncActive = false;
            }
            return latestConfirmedUtc;
        }

        public void Dispose()
        {
            _flushTimer.Dispose();
            _flushLock.Dispose();
        }
    }
}