using EliteJournalReader;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;

namespace ODEliteTracker.EDSM
{
    public sealed class EdsmLogProcessor : LogProcessorBase, IAsyncDisposable
    {
        private readonly EdsmApiService _edsmService;
        private readonly IODDatabaseProvider _database;
        private readonly IManageJournalEvents _journalManager;
        private readonly TimeSpan _eventAgeLimit = TimeSpan.FromMinutes(5);

        private CancellationTokenSource? _historySyncCts;
        private JournalCommander? _currentCommander;
        private int _commanderId;
        private volatile bool _historySyncRunning;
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

        public EdsmLogProcessor(EdsmApiService edsmService, IODDatabaseProvider database, IManageJournalEvents journalManager)
        {
            _edsmService = edsmService;
            _database = database;
            _journalManager = journalManager;
            _journalManager.RegisterLogProcessor(this);

            _edsmService.OnLiveBatchUploaded = syncedUtc =>
            {
                // While a history sync runs it owns the watermark, otherwise a failed sync would leave a gap
                if (_historySyncRunning || _currentCommander is not { CanUseEdsm: true })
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

        public void TriggerHistorySync(int commanderId)
        {
            CancelPendingHistorySync();

            var cmdr = _database.GetCommander(commanderId);
            if (cmdr is null || !cmdr.CanUseEdsm)
                return;

            _currentCommander = cmdr;
            _edsmService.CommanderName = cmdr.EffectiveEdsmCommanderName;
            _edsmService.ApiKey = cmdr.EdsmApiKey;

            var sinceUtc = cmdr.LastEdsmSyncUtc > DateTime.MinValue
                ? cmdr.LastEdsmSyncUtc
                : DateTime.UtcNow.AddDays(-7);

            // Stream all event types from SQLite in constant O(1) memory
            var allEventTypes = Enum.GetValues<JournalTypeEnum>().ToList();

            var syncCts = new CancellationTokenSource();
            _historySyncCts = syncCts;
            var ct = syncCts.Token;
            _historySyncRunning = true;

            _ = Task.Run(async () =>
            {
                try
                {
                    await _edsmService.StreamAndUploadHistoryAsync(
                        callback => _database.GetJournalsStream(
                            commanderId,
                            allEventTypes,
                            sinceUtc,
                            async entry =>
                            {
                                if (entry.TimeStamp > cmdr.LastEdsmSyncUtc)
                                {
                                    await callback(entry);
                                }
                            },
                            progress: null),
                        onBatchSynced: syncedUtc =>
                        {
                            if (_currentCommander?.Id == commanderId)
                            {
                                // Only ever move the watermark forward
                                if (syncedUtc <= _currentCommander.LastEdsmSyncUtc)
                                    return;

                                _currentCommander = _currentCommander with { LastEdsmSyncUtc = syncedUtc };
                            }
                            _database.UpdateCommanderEdsmSync(commanderId, syncedUtc);
                        },
                        ct);
                }
                catch (OperationCanceledException)
                {
                    // Expected when switching commanders or shutting down
                }
                finally
                {
                    if (ReferenceEquals(_historySyncCts, syncCts))
                        _historySyncRunning = false;
                }
            }, ct);
        }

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