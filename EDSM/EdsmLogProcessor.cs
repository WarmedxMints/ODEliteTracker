using EliteJournalReader;
using ODEliteTracker.Database;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.Views.Dialogs;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;

namespace ODEliteTracker.EDSM
{
    /// <summary>What has not been sent to EDSM.</summary>
    /// <param name="SentUntilUtc">DateTime.MinValue if nothing ever has been.</param>
    public sealed record EdsmBacklog(int CommanderId, string CommanderName, DateTime SentUntilUtc, int Unsent);

    public sealed class EdsmLogProcessor : LogProcessorBase, IAsyncDisposable
    {
        private readonly EdsmApiService _edsmService;
        private readonly ODEliteTrackerDatabaseProvider _database;
        private readonly AppLogService _appLog;
        private readonly IManageJournalEvents _journalManager;
        private readonly TimeSpan _eventAgeLimit = TimeSpan.FromMinutes(5);

        private CancellationTokenSource? _historySyncCts;
        private JournalCommander? _currentCommander;
        private int _commanderId;
        private volatile bool _historySyncRunning;
        // There is something older still to send, so what is sent live can't mark everything as sent
        private volatile bool _isBehind;

        // A busy day of playing without the app is less than this
        private const int MostSentUnasked = 2500;

        /// <summary>Shows the user what there is to send, and calls SendFrom with what they choose.</summary>
        public Action<EdsmLogProcessor, EdsmBacklog> AskUser { get; set; } = EdsmSyncDialog.Ask;

        public override bool ShowLogParserActivity => false;
        public override string StoreName => "EDSM";

        // During startup loading, only stream what is needed to know the game version, location, ship, and if on a crew or in Arena;
        // missed historical events are streamed in the background via TriggerHistorySync().
        public override Dictionary<JournalTypeEnum, bool> EventsToParse { get; } =
            Enum.GetValues<JournalTypeEnum>().ToDictionary(
                e => e,
                e => e is JournalTypeEnum.Fileheader or JournalTypeEnum.LoadGame or JournalTypeEnum.GameModeChange
                    or JournalTypeEnum.JoinACrew or JournalTypeEnum.QuitACrew
                    or JournalTypeEnum.Embark or JournalTypeEnum.Disembark
                    or JournalTypeEnum.Location or JournalTypeEnum.FSDJump or JournalTypeEnum.CarrierJump
                    or JournalTypeEnum.Docked or JournalTypeEnum.Undocked
                    or JournalTypeEnum.Loadout or JournalTypeEnum.ShipyardSwap or JournalTypeEnum.ShipyardBuy or JournalTypeEnum.SetUserShipName);

        public EdsmLogProcessor(EdsmApiService edsmService, IODDatabaseProvider database, IManageJournalEvents journalManager, AppLogService appLog)
        {
            _edsmService = edsmService;
            _database = (ODEliteTrackerDatabaseProvider)database;
            _appLog = appLog;
            _journalManager = journalManager;
            _journalManager.RegisterLogProcessor(this);

            _edsmService.OnLiveBatchUploaded = syncedUtc =>
            {
                // While a history sync runs it owns the watermark, and one that failed or is waiting for an answer would be left with a gap
                if (_historySyncRunning || _isBehind || _currentCommander is not { CanUseEdsm: true })
                    return;

                // Only ever move the watermark forward
                if (syncedUtc <= _currentCommander.LastEdsmSyncUtc)
                    return;

                var cmdrId = _currentCommander.Id;
                _database.UpdateCommanderEdsmSync(cmdrId, syncedUtc);
                _currentCommander = _currentCommander with { LastEdsmSyncUtc = syncedUtc };
            };
        }

        public override void RunBeforeParsingHistory(int currentCmdrId)
        {
            CancelPendingHistorySync();
            _isBehind = false;
            _commanderId = currentCmdrId;
            _currentCommander = _database.GetCommander(currentCmdrId);

            if (_currentCommander is null || !_currentCommander.CanUseEdsm)
            {
                _edsmService.CommanderName = string.Empty;
                _edsmService.ApiKey = string.Empty;
                return;
            }

            _edsmService.CommanderName = _currentCommander.EffectiveEdsmCommanderName;
            _edsmService.ApiKey = _currentCommander.EdsmApiKey;
        }

        // Only scan the last 24 hours during the loading screen
        public override DateTime GetJournalAge(DateTime defaultAge)
            => DateTime.UtcNow.AddDays(-1);

        public override Task ParseHistoryStream(JournalEntry entry)
        {
            if (entry.OriginalEvent is not null)
            {
                _edsmService.ProcessJournalEvent(entry.OriginalEvent, isLive: false);
            }
            return Task.CompletedTask;
        }

        public override void RunAfterParsingHistory()
        {
            if (_currentCommander is { CanUseEdsm: true })
            {
                TriggerHistorySync(_currentCommander.Id);
            }
        }

        /// <summary>Applies saved settings for the active commander without needing a reload.</summary>
        public void ApplySettings(JournalCommander commander)
        {
            if (!commander.CanUseEdsm)
            {
                CancelPendingHistorySync();
                _currentCommander = commander;
                _edsmService.Disable();
                return;
            }

            // Only catch up if EDSM was just turned on or the account changed
            if (_edsmService.CommanderName != commander.EffectiveEdsmCommanderName || _edsmService.ApiKey != commander.EdsmApiKey)
                TriggerHistorySync(commander.Id);
        }

        /// <param name="isChosen">The user has said to send it all, so isn't asked.</param>
        public void TriggerHistorySync(int commanderId, bool isChosen = false)
        {
            CancelPendingHistorySync();

            var cmdr = _database.GetCommander(commanderId);
            if (cmdr is null || !cmdr.CanUseEdsm)
                return;

            _currentCommander = cmdr;
            _edsmService.CommanderName = cmdr.EffectiveEdsmCommanderName;
            _edsmService.ApiKey = cmdr.EdsmApiKey;

            var syncCts = new CancellationTokenSource();
            _historySyncCts = syncCts;
            var ct = syncCts.Token;
            _historySyncRunning = true;

            _ = Task.Run(async () =>
            {
                var isUpToDate = false;
                try
                {
                    if (!isChosen)
                    {
                        var unsent = await CountUnsentAsync(commanderId, cmdr.LastEdsmSyncUtc, ct);
                        ct.ThrowIfCancellationRequested();
                        if (unsent > MostSentUnasked)
                        {
                            AskUser(this, new(commanderId, cmdr.Name, cmdr.LastEdsmSyncUtc, unsent));
                            return;
                        }
                    }
                    isUpToDate = await SendHistoryAsync(cmdr, ct);
                }
                catch (OperationCanceledException)
                {
                    // Expected when switching commanders or shutting down
                }
                catch (Exception ex)
                {
                    _appLog.Error("EDSM", $"History sync failed: {ex.Message}", ex);
                }
                finally
                {
                    if (ReferenceEquals(_historySyncCts, syncCts))
                    {
                        _isBehind = !isUpToDate;
                        _historySyncRunning = false;
                    }
                }
            }, ct);
        }

        private Task<bool> SendHistoryAsync(JournalCommander cmdr, CancellationToken ct)
        {
            // Stream all event types from SQLite in constant O(1) memory
            var allEventTypes = Enum.GetValues<JournalTypeEnum>().ToList();

            // From the login before, as only that has the game version and what follows it the ship and system
            var login = _database.GetLatestEventTime(cmdr.Id, JournalTypeEnum.LoadGame, cmdr.LastEdsmSyncUtc) ?? cmdr.LastEdsmSyncUtc;
            var start = _database.GetLatestEventTime(cmdr.Id, JournalTypeEnum.Fileheader, login) ?? login;

            return _edsmService.StreamAndUploadHistoryAsync(
                callback => _database.GetJournalsStream(
                    cmdr.Id,
                    allEventTypes,
                    start,
                    callback,
                    progress: null),
                cmdr.LastEdsmSyncUtc,
                onBatchSynced: syncedUtc =>
                {
                    if (_currentCommander?.Id == cmdr.Id)
                    {
                        // Only ever move the watermark forward
                        if (syncedUtc <= _currentCommander.LastEdsmSyncUtc)
                            return;

                        _currentCommander = _currentCommander with { LastEdsmSyncUtc = syncedUtc };
                    }
                    _database.UpdateCommanderEdsmSync(cmdr.Id, syncedUtc);
                },
                ct);
        }

        #region Asking what to send
        /// <summary>How many saved events after a time EDSM would take. A few of them can still be left out when sending, such as those from another commander's ship.</summary>
        public async Task<int> CountUnsentAsync(int commanderId, DateTime afterUtc, CancellationToken ct = default)
        {
            await _edsmService.EnsureDiscardListLoadedAsync(ct);
            return await Task.Run(() => _database.GetEventCounts(commanderId, afterUtc).Where(x => !_edsmService.IsDiscarded(x.Key.ToString())).Sum(x => x.Value), ct);
        }

        /// <summary>Asks what to send however little there is.</summary>
        /// <returns>False if nothing can be sent for this commander.</returns>
        public async Task<bool> AskAsync(int commanderId)
        {
            if (commanderId != _commanderId || _database.GetCommander(commanderId) is not { CanUseEdsm: true } cmdr)
                return false;

            AskUser(this, new(commanderId, cmdr.Name, cmdr.LastEdsmSyncUtc, await CountUnsentAsync(commanderId, cmdr.LastEdsmSyncUtc)));
            return true;
        }

        /// <summary>Sends everything after a time, and marks what is before it as sent.</summary>
        public void SendFrom(int commanderId, DateTime afterUtc)
        {
            _database.UpdateCommanderEdsmSync(commanderId, afterUtc);
            // They could have changed commander since being asked, and it is sent the next time this one is chosen
            if (commanderId == _commanderId)
                TriggerHistorySync(commanderId, true);
        }
        #endregion

        public override void ParseJournalEvent(JournalEntry evt)
        {
            // The selected commander changes before our state is reset, so ignore the new one's events until then
            if (evt.OriginalEvent is null || evt.CommanderID != _commanderId)
                return;

            bool isFreshLiveEvent = IsLive && (DateTime.UtcNow - evt.TimeStamp) <= _eventAgeLimit;
            _edsmService.ProcessJournalEvent(evt.OriginalEvent, isLive: isFreshLiveEvent);
        }

        public override void SaveData()
        {
            CancelPendingHistorySync();

            if (_edsmService.PendingCount > 0)
            {
                Task.Run(() => _edsmService.FlushAsync(TimeSpan.FromSeconds(3)))
                    .GetAwaiter()
                    .GetResult();
            }
        }

        public override void ClearData()
        {
            CancelPendingHistorySync();
            _edsmService.ResetState();
        }

        private void CancelPendingHistorySync()
        {
            if (_historySyncCts is null)
                return;

            _historySyncCts.Cancel();
            _historySyncCts.Dispose();
            _historySyncCts = null;
            _historySyncRunning = false;
        }

        public async ValueTask DisposeAsync()
        {
            CancelPendingHistorySync();
            await _edsmService.FlushAsync(TimeSpan.FromSeconds(3));
            _edsmService.Dispose();
        }
    }
}