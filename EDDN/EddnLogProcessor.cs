using EliteJournalReader;
using Newtonsoft.Json.Linq;
using ODCapi.Services;
using ODEliteTracker.Extensions;
using ODEliteTracker.Stores;
using ODJournalDatabase.Database.Interfaces;
using ODJournalDatabase.JournalManagement;

namespace ODEliteTracker.EDDN
{
    public sealed class EddnLogProcessor : LogProcessorBase, IAsyncDisposable
    {
        private readonly EddnService _eddnService;
        private readonly CAPIService _capiService;
        private readonly IManageJournalEvents journalManager;
        private CancellationTokenSource? _capiDockCts;
        private int _commanderId;
        private ulong _lastCapiShipyardMarketId;
        private DateTime _lastCapiShipyardFetchUtc = DateTime.MinValue;
        public override string StoreName => "EDDN";
        public override bool ShowLogParserActivity => false;
        public override Dictionary<JournalTypeEnum, bool> EventsToParse => new()
        {
            // Session, location, and docking context (true = replay recent history on startup)
            { JournalTypeEnum.Fileheader, true },
            { JournalTypeEnum.LoadGame, true },
            { JournalTypeEnum.GameModeChange, true },
            { JournalTypeEnum.Commander, true },
            { JournalTypeEnum.Location, true },
            { JournalTypeEnum.FSDJump, true },
            { JournalTypeEnum.CarrierJump, true },
            { JournalTypeEnum.Docked, true },
            { JournalTypeEnum.Undocked, true },
            { JournalTypeEnum.ApproachBody, true },
            { JournalTypeEnum.LeaveBody, true },
            { JournalTypeEnum.SupercruiseExit, true },
            { JournalTypeEnum.JoinACrew, true },
            { JournalTypeEnum.QuitACrew, true },
        
            // Live-only journal schemas (false = skip during history replay, send live only)
            { JournalTypeEnum.ApproachSettlement, false },
            { JournalTypeEnum.CodexEntry, false },
            { JournalTypeEnum.DockingDenied, false },
            { JournalTypeEnum.DockingGranted, false },
            { JournalTypeEnum.FSSAllBodiesFound, false },
            { JournalTypeEnum.FSSBodySignals, false },
            { JournalTypeEnum.FSSDiscoveryScan, false },
            { JournalTypeEnum.FSSSignalsDiscovered, false },
            { JournalTypeEnum.NavBeaconScan, false },
            { JournalTypeEnum.Scan, false },
            { JournalTypeEnum.ScanBaryCentre, false },
            { JournalTypeEnum.ScanOrganic, false },
            { JournalTypeEnum.SAASignalsFound, false },
        
            // Companion file trigger events (false = live only)
            { JournalTypeEnum.Market, false },
            { JournalTypeEnum.Outfitting, false },
            { JournalTypeEnum.Shipyard, false },
            { JournalTypeEnum.FCMaterials, false },
            { JournalTypeEnum.NavRoute, false }
        };


        public EddnLogProcessor(EddnService eddnService, CAPIService capiService, IManageJournalEvents journalManager)
        {
            _eddnService = eddnService;
            _capiService = capiService;
            this.journalManager = journalManager;

            this.journalManager.RegisterLogProcessor(this);
            // Subscribe to raw CAPI JSON events so EDDN receives unsanitized market/shipyard/outfitting data
            _capiService.RawMarketReceived += OnRawCapiMarketReceived;
            _capiService.RawShipyardReceived += OnRawCapiShipyardReceived;
        }

        // Only scan the last 24 hours on startup to hydrate current system/docking state
        public override DateTime GetJournalAge(DateTime defaultAge)
        {
            return DateTime.UtcNow.AddDays(-1);
        }

        public override void SaveData()
        {
            CancelPendingCapiShipyard();

            if (_eddnService.PendingCount > 0)
            {
                Task.Run(() => _eddnService.FlushAsync(TimeSpan.FromSeconds(3)))
                    .GetAwaiter()
                    .GetResult();
            }
        }

        public override void ClearData()
        {
            CancelPendingCapiShipyard();
            _eddnService.ResetFullState();
        }

        public override void RunBeforeParsingHistory(int currentCmdrId)
        {
            _commanderId = currentCmdrId;
        }

        private readonly TimeSpan _eventAgeLimit = TimeSpan.FromMinutes(5);
        public override void ParseJournalEvent(JournalEntry evt)
        {
            // The selected commander changes before our state is reset, so ignore the new one's events until then
            if (evt.OriginalEvent is null || evt.CommanderID != _commanderId)
                return;

            bool isFreshLiveEvent = IsLive && (DateTime.UtcNow - evt.TimeStamp.ToUniversalTime()) <= _eventAgeLimit;
            // Always update state; upload to EDDN only when the event is live and recent
            _eddnService.ProcessJournalEvent(evt.OriginalEvent, isLive: isFreshLiveEvent);

            if (!isFreshLiveEvent)
                return;

            // Auto-trigger CAPI /shipyard on Docked (populates outfitting/2, outfitting/3 & shipyard/2) or location
            var shouldTrigger = evt.EventType == JournalTypeEnum.Docked
                || (evt.EventType == JournalTypeEnum.Location && evt.OriginalEvent["Docked"].GetBool() == true);
            if (shouldTrigger)
            {
                ulong? marketId = evt.OriginalEvent["MarketID"].GetULong();
                if (marketId.HasValue && marketId.Value > 0)
                {
                    ScheduleCapiShipyardFetch(marketId.Value);
                }
                return;
            }

            if (evt.EventType is JournalTypeEnum.Undocked or JournalTypeEnum.FSDJump or JournalTypeEnum.CarrierJump)
            {
                CancelPendingCapiShipyard();
                return;
            }

            // Handle companion JSON files written alongside the journal log
            string? journalDirectory = evt.Directory;
            if (string.IsNullOrEmpty(journalDirectory))
                return;

            switch (evt.EventType)
            {
                case JournalTypeEnum.Market:
                    {
                        ulong? marketId = evt.OriginalEvent["MarketID"]?.Value<ulong>();
                        if (marketId.HasValue && marketId.Value > 0)
                            _ = _eddnService.EnqueueMarketFromFileAsync(journalDirectory, marketId.Value);
                        break;
                    }
                case JournalTypeEnum.Outfitting:
                    {
                        ulong? marketId = evt.OriginalEvent["MarketID"]?.Value<ulong>();
                        if (marketId.HasValue && marketId.Value > 0)
                            _ = _eddnService.EnqueueOutfittingFromFileAsync(journalDirectory, marketId.Value);
                        break;
                    }
                case JournalTypeEnum.Shipyard:
                    {
                        ulong? marketId = evt.OriginalEvent["MarketID"]?.Value<ulong>();
                        if (marketId.HasValue && marketId.Value > 0)
                            _ = _eddnService.EnqueueShipyardFromFileAsync(journalDirectory, marketId.Value);
                        break;
                    }
                case JournalTypeEnum.FCMaterials:
                    {
                        ulong? marketId = evt.OriginalEvent["MarketID"]?.Value<ulong>();
                        if (marketId.HasValue && marketId.Value > 0)
                            _ = _eddnService.EnqueueFcMaterialsFromFileAsync(journalDirectory, marketId.Value, evt.TimeStamp.ToUniversalTime());
                        break;
                    }
                case JournalTypeEnum.NavRoute:
                    {
                        _ = _eddnService.EnqueueNavRouteFromFileAsync(journalDirectory);
                        break;
                    }
            }
        }

        private void ScheduleCapiShipyardFetch(ulong marketId)
        {
            if (!_eddnService.IsEnabledForActiveCommander)
                return;

            // Avoid hitting Frontier CAPI repeatedly if docking/relogging at the same station within 30s
            if (_lastCapiShipyardMarketId == marketId && (DateTime.UtcNow - _lastCapiShipyardFetchUtc) < TimeSpan.FromSeconds(30))
                return;

            string? commanderName = _eddnService.ActiveCommanderName;
            if (string.IsNullOrEmpty(commanderName))
                return;

            CancelPendingCapiShipyard();
            var cts = new CancellationTokenSource();
            _capiDockCts = cts;

            _ = Task.Run(async () =>
            {
                try
                {
                    // Brief delay to allow CAPI backend to update lastStarport after docking
                    await Task.Delay(TimeSpan.FromSeconds(2), cts.Token);

                    if (cts.Token.IsCancellationRequested || !_eddnService.IsCurrentlyDocked || !_eddnService.IsEnabledForActiveCommander)
                        return;

                    _lastCapiShipyardMarketId = marketId;
                    _lastCapiShipyardFetchUtc = DateTime.UtcNow;

                    await _capiService.GetShipyardAsync(commanderName);
                }
                catch (OperationCanceledException)
                {
                    // Undocked before delay elapsed
                }
                catch (Exception)
                {
                    // Never crash background watcher on transient CAPI errors
                }
            }, cts.Token);
        }

        private void CancelPendingCapiShipyard()
        {
            if (_capiDockCts != null)
            {
                _capiDockCts.Cancel();
                _capiDockCts.Dispose();
                _capiDockCts = null;
            }
        }

        private bool IsCapiPayloadForActiveCommander(JObject rawJson)
        {
            string? activeCmdr = _eddnService.ActiveCommanderName;
            if (string.IsNullOrEmpty(activeCmdr))
                return false;

            string? payloadCmdr = rawJson["commander"]?["name"]?.Value<string>();
            if (!string.IsNullOrEmpty(payloadCmdr) && !payloadCmdr.Equals(activeCmdr, StringComparison.OrdinalIgnoreCase))
                return false;

            return true;
        }

        private void OnRawCapiMarketReceived(object? sender, JObject rawMarketJson)
        {
            if (!IsLive || !IsCapiPayloadForActiveCommander(rawMarketJson))
                return;

            _eddnService.EnqueueRawCapiMarket(rawMarketJson);
            _eddnService.EnqueueRawCapiFcMaterials(rawMarketJson);
        }

        private void OnRawCapiShipyardReceived(object? sender, JObject rawShipyardJson)
        {
            if (!IsLive || !IsCapiPayloadForActiveCommander(rawShipyardJson))
                return;

            // Frontier CAPI /shipyard returns both modules (outfitting/2 and 3) and ships (shipyard/2)
            _eddnService.EnqueueRawCapiShipyard(rawShipyardJson);
            _eddnService.EnqueueRawCapiOutfitting(rawShipyardJson);
        }

#if DEBUG
        public async Task ReplaySampleEventsToTestAsync(int commanderId, IODDatabaseProvider database)
        {
            if (!_eddnService.UseTestSchemas)
                throw new InvalidOperationException("Refusing to replay history while UseTestSchemas is false!");

            // First replay recent session/location context with original timestamps
            //    so _starSystem, _systemAddress, _starPos, _gameVersion, and _gameBuild are hydrated!
            var contextTypes = new List<JournalTypeEnum>
            {
                JournalTypeEnum.Fileheader,
                JournalTypeEnum.LoadGame,
                JournalTypeEnum.Location,
                JournalTypeEnum.FSDJump,
                JournalTypeEnum.Docked
            };

            var recentContext = new List<JournalEntry>();
            await database.GetJournalsStream(
                commanderId,
                contextTypes,
                DateTime.UtcNow.AddDays(-7),
                entry =>
                {
                    recentContext.Add(entry);
                    return Task.CompletedTask;
                },
                progress: null);

            foreach (var ctx in recentContext.OrderBy(e => e.TimeStamp).TakeLast(10))
            {
                if (ctx.OriginalEvent is not null)
                {
                    _eddnService.ProcessJournalEvent(ctx.OriginalEvent, isLive: false);
                }
            }

            // Grab one sample of each EDDN-supported event type from the last 30 days
            var targetTypes = EventsToParse.Keys
                .Where(k => k is not (JournalTypeEnum.Fileheader or JournalTypeEnum.LoadGame or JournalTypeEnum.Commander
                    or JournalTypeEnum.Market or JournalTypeEnum.Outfitting or JournalTypeEnum.Shipyard
                    or JournalTypeEnum.FCMaterials or JournalTypeEnum.NavRoute
                    or JournalTypeEnum.JoinACrew or JournalTypeEnum.QuitACrew
                    or JournalTypeEnum.ApproachBody or JournalTypeEnum.LeaveBody or JournalTypeEnum.SupercruiseExit))
                .ToList();

            var samplesByType = new Dictionary<JournalTypeEnum, JournalEntry>();
            await database.GetJournalsStream(
                commanderId,
                targetTypes,
                DateTime.UtcNow.AddDays(-30),
                entry =>
                {
                    samplesByType[entry.EventType] = entry; // Keeps the most recent sample of each type
                    return Task.CompletedTask;
                },
                progress: null);

            // 3. Rewrite timestamps to UTC now and send to EDDN /test
            foreach (var sample in samplesByType.Values)
            {
                if (sample.OriginalEvent is null)
                    continue;

                var clone = (JObject)sample.OriginalEvent.DeepClone();
                clone["timestamp"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

                // Ensure StarSystem / SystemAddress / StarPos exist if testing an older event from another system
                _eddnService.ProcessJournalEvent(clone, isLive: true);
                await Task.Delay(250);
            }
        }
#endif

        public async ValueTask DisposeAsync()
        {
            CancelPendingCapiShipyard();
            _capiService.RawMarketReceived -= OnRawCapiMarketReceived;
            _capiService.RawShipyardReceived -= OnRawCapiShipyardReceived;
            await _eddnService.FlushAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
            base.Dispose();
        }

        public override void Dispose()
        {
            CancelPendingCapiShipyard();
            _capiService.RawMarketReceived -= OnRawCapiMarketReceived;
            _capiService.RawShipyardReceived -= OnRawCapiShipyardReceived;
            base.Dispose();
        }
    }
}