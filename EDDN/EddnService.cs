using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Extensions;
using ODEliteTracker.Helpers;
using ODEliteTracker.Services;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;

namespace ODEliteTracker.EDDN
{
    public sealed class EddnService : IAsyncDisposable, IDisposable
    {
        private const string LogCategory = "EDDN";
        private readonly AppLogService _appLog;
        private readonly record struct EddnQueueItem(string Description, string Payload, int Attempt = 1);
        private const int MaxUploadAttempts = 5;
        private const string EddnUploadUrl = "https://eddn.edcd.io:4430/upload/";

        // Strict allowlist for https://eddn.edcd.io/schemas/journal/1
        private static readonly HashSet<string> JournalSchemaEvents = new(StringComparer.OrdinalIgnoreCase)
        {
            "CarrierJump",
            "Docked",
            "FSDJump",
            "Location",
            "SAASignalsFound",
            "Scan"
        };

        // Personal/disallowed keys in journal/1 messages
        private static readonly HashSet<string> DisallowedJournalKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            "ActiveFine",
            "BoostUsed",
            "CockpitBreach",
            "FuelLevel",
            "FuelUsed",
            "HappiestSystem",
            "HomeSystem",
            "IsNewEntry",
            "JumpDist",
            "Latitude",
            "Longitude",
            "MyReputation",
            "NewTraitsDiscovered",
            "SquadronFaction",
            "Traits",
            "VoucherAmount",
            "Wanted"
        };

        // Stations that are always on a planet's surface. SurfaceStation isn't one, Docked also has it for construction
        // depots in space, and for new stations until the maintenance after they are completed
        private static readonly HashSet<string> PlanetaryStationTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            "CraterOutpost",
            "CraterPort",
            "OnFootSettlement",
            "PlanetaryConstructionDepot"
        };

        // Allowed keys inside each signal object of fsssignaldiscovered/1
        private static readonly HashSet<string> AllowedFssSignalItemKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            "timestamp",
            "SignalName",
            "SignalType",
            "IsStation",
            "USSType",
            "SpawningState",
            "SpawningFaction",
            "SpawningPower",
            "OpposingPower",
            "ThreatLevel"
        };



        private static bool IsValidOutfittingModule(string sku) => sku.StartsWith("Hpt_", StringComparison.OrdinalIgnoreCase)
                                                                   || (sku.StartsWith("Int_", StringComparison.OrdinalIgnoreCase)
                                                                       && !sku.Equals("Int_PlanetApproachSuite", StringComparison.OrdinalIgnoreCase))
                                                                   || sku.StartsWith("Armour_", StringComparison.OrdinalIgnoreCase)
                                                                   || sku.Contains("_Armour_", StringComparison.OrdinalIgnoreCase);
        private readonly HttpClient _httpClient;
        private readonly Channel<EddnQueueItem> _uploadQueue;
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _workerTask;

        private readonly string _softwareName;
        private readonly string _softwareVersion;
        private readonly Func<bool> _isEddnEnabled;
        private readonly object _stateLock = new();

        // Recent payload SHA-256 hashes to deduplicate CAPI vs companion JSON files
        private readonly ConcurrentDictionary<string, DateTime> _recentPayloadHashes = new();
        private readonly ConcurrentDictionary<string, DateTime> _recentCapiUploads = new();
        // Hashes of queued messages, so an event the game logs twice is only sent once
        private readonly ConcurrentDictionary<string, DateTime> _recentMessageHashes = new();
        private int _pendingCount;

        // Tracked session & system state
        private int _sessionId;
        private string? _commanderName;
        private string? _gameVersion;
        private string? _gameBuild;
        private bool _isBeta;
        private bool _isLegacy;
        private bool _horizons = true;
        private bool _odyssey = true;
        private bool _isNonMainGame;
        // Crewing another ship remotely. The game logs the captain's location, with a blank station when docked
        private bool _onCrew;
        private string? _starSystem;
        // The planet we are in orbital cruise of, or on
        private string? _planetName;
        private JArray? _starPos;
        private ulong? _systemAddress;

        // Odyssey logs the arrival signals before the FSDJump/Location event, so they are held until it arrives
        private static readonly TimeSpan HeldFssSignalsMaxAge = TimeSpan.FromMinutes(5);
        private readonly List<(DateTime HeldAtUtc, JObject Event)> _heldFssSignals = [];

        // Tracked docking state for Market / Outfitting / Shipyard / FCMaterials validation
        private bool _isDocked;
        private ulong? _dockedMarketId;
        private string? _dockedStationName;
        private string? _dockedStarSystem;

        public bool UseTestSchemas { get; set; }
        public TimeSpan CompanionFileReadDelay { get; set; } = TimeSpan.FromMilliseconds(500);

        // EDDN requires at least 1 minute before retrying a failed message
        public TimeSpan RetryDelay { get; set; } = TimeSpan.FromMinutes(1);

        // Debug builds append every upload and its result to a daily file in this folder
        public string PayloadLogDirectory { get; set; } = @"C:\Temp";

        public int PendingCount => Math.Max(0, Volatile.Read(ref _pendingCount));

        public bool IsEnabledForActiveCommander => _isEddnEnabled();

        public string? ActiveCommanderName
        {
            get { lock (_stateLock) return _commanderName; }
        }

        public bool IsCurrentlyDocked
        {
            get { lock (_stateLock) return _isDocked && _dockedMarketId.HasValue; }
        }

        public EddnService(HttpClient httpClient, string softwareName, string softwareVersion, Func<bool> isEddnEnabled, AppLogService appLog)
        {
            _httpClient = httpClient;
            _softwareName = softwareName;
            _softwareVersion = softwareVersion;
            _isEddnEnabled = isEddnEnabled;
            _appLog = appLog;
            _uploadQueue = Channel.CreateBounded<EddnQueueItem>(new BoundedChannelOptions(500)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false
            }, _ => Interlocked.Decrement(ref _pendingCount));

            _workerTask = Task.Run(() => ProcessQueueAsync(_cts.Token));
        }

        public void ResetFullState()
        {
            lock (_stateLock)
            {
                _sessionId++;
                _commanderName = null;
                _gameVersion = null;
                _gameBuild = null;
                _isBeta = false;
                _isLegacy = false;
                _horizons = true;
                _odyssey = true;
                _starSystem = null;
                _starPos = null;
                _systemAddress = null;
                _isDocked = false;
                _dockedMarketId = null;
                _dockedStationName = null;
                _dockedStarSystem = null;
                _isNonMainGame = false;
                _onCrew = false;
                _heldFssSignals.Clear();
            }
        }

        /// <summary>Forgets where the commander is until the next Location or jump. Call with the state lock held.</summary>
        private void ClearLocation()
        {
            _starSystem = null;
            _starPos = null;
            _systemAddress = null;
            _planetName = null;
            _isDocked = false;
            _dockedMarketId = null;
            _dockedStationName = null;
            _dockedStarSystem = null;
            _heldFssSignals.Clear();
        }

        /// <summary>
        /// Processes both historical (for state hydration) and live journal events.
        /// Uploads are ONLY queued when isLive == true.
        /// </summary>
        public void ProcessJournalEvent(JObject rawEvent, bool isLive)
        {
            string? eventName = rawEvent["event"]?.Value<string>();
            if (string.IsNullOrEmpty(eventName))
                return;

            UpdateSessionState(eventName, rawEvent);

            if (!isLive || !CanUpload() || _isNonMainGame)
                return;

            var station = rawEvent["StationName"]?.Value<string>();
            string? message = null;
            switch (eventName)
            {
                case "ApproachSettlement":
                    // EDDN needs the position, the game can leave it out when loading in at a settlement
                    if (rawEvent["Latitude"].GetDouble() is null || rawEvent["Longitude"].GetDouble() is null)
                        return;

                    EnqueueSystemAugmentedEvent("approachsettlement/1", rawEvent);
                    return;

                case "CodexEntry":
                    EnqueueCodexEntry(rawEvent);
                    return;

                case "DockingDenied":
                    var reason = rawEvent["Reason"]?.Value<string>();
                    if (!string.IsNullOrEmpty(reason) && !string.IsNullOrEmpty(station))
                    {
                        reason = EliteJournalReaderHelpers.DockingDeniedReasonToString(reason);
                        message = $"Docking Denied | {reason} | {station}";
                    }
                    EnqueueHorizonsOdysseyOnlyEvent("dockingdenied/1", rawEvent, message);
                    return;

                case "DockingGranted":
                    var pad = rawEvent["LandingPad"]?.Value<string>();
                    if (!string.IsNullOrEmpty(station) && !string.IsNullOrEmpty(pad))
                    {
                        message = $"Docking Granted | {station} | Pad {pad}";
                    }
                    EnqueueHorizonsOdysseyOnlyEvent("dockinggranted/1", rawEvent, message);
                    return;

                case "FSSAllBodiesFound":
                    EnqueueFssAllBodiesFound(rawEvent);
                    return;

                case "FSSBodySignals":
                    EnqueueSystemAugmentedEvent("fssbodysignals/1", rawEvent);
                    return;

                case "FSSDiscoveryScan":
                    EnqueueFssDiscoveryScan(rawEvent);
                    return;

                case "FSSSignalsDiscovered":
                case "FSSSignalDiscovered":
                    EnqueueFssSignalsDiscovered(rawEvent);
                    return;

                case "NavBeaconScan":
                    EnqueueSystemAugmentedEvent("navbeaconscan/1", rawEvent);
                    return;

                case "Undocked":
                    _recentCapiUploads.Clear();
                    _recentPayloadHashes.Clear();
                    return;
                case "ScanBaryCentre":
                    EnqueueSystemAugmentedEvent("scanbarycentre/1", rawEvent);
                    return;

                case "ScanOrganic":
                    EnqueueScanOrganic(rawEvent);
                    return;
            }

            if (JournalSchemaEvents.Contains(eventName))
            {
                EnqueueJournalEvent(eventName, rawEvent);
            }

            if (eventName is "FSDJump" or "Location" or "CarrierJump")
                SendHeldFssSignals();
        }


        private bool CanUpload()
        {
            if (!_isEddnEnabled())
                return false;

            lock (_stateLock)
            {
                return !_isBeta
                    && !_isLegacy
                    && !_onCrew
                    && !string.IsNullOrEmpty(_commanderName)
                    && !string.IsNullOrEmpty(_gameVersion);
            }
        }

        private int CurrentSessionId
        {
            get { lock (_stateLock) return _sessionId; }
        }

        /// <summary>Checks the commander hasn't been changed while a companion file was being read.</summary>
        private bool CanStillUpload(int sessionId) => CurrentSessionId == sessionId && CanUpload();

        private void UpdateSessionState(string eventName, JObject raw)
        {
            if (eventName.Equals("GameModeChange", StringComparison.OrdinalIgnoreCase))
            {
                var mode = raw["GameMode"]?.Value<string>();
                _isNonMainGame = !string.IsNullOrEmpty(mode)
                    && !string.Equals(mode, "MainGame", StringComparison.OrdinalIgnoreCase);
                return;
            }

            if (_isNonMainGame)
                return;

            lock (_stateLock)
            {
                switch (eventName)
                {
                    case "JoinACrew":
                    case "QuitACrew":
                    case "LoadGame" when _onCrew:
                        _onCrew = eventName == "JoinACrew" && JournalUploadRules.IsOtherCaptain(raw, _commanderName);
                        ClearLocation();
                        break;
                }

                if (_onCrew)
                    return;

                switch (eventName)
                {
                    case "Fileheader":
                    case "LoadGame":
                        string? gameVersion = raw["gameversion"]?.Value<string>();
                        if (!string.IsNullOrEmpty(gameVersion))
                        {
                            _gameVersion = gameVersion;
                            _isBeta = gameVersion.Contains("Beta", StringComparison.OrdinalIgnoreCase)
                                   || gameVersion.Contains("Alpha", StringComparison.OrdinalIgnoreCase);
                            _isLegacy = gameVersion.StartsWith("3.", StringComparison.Ordinal);
                        }

                        string? build = raw["build"]?.Value<string>();
                        if (!string.IsNullOrEmpty(build))
                            _gameBuild = build;

                        if (raw["Horizons"]?.Type == JTokenType.Boolean)
                            _horizons = raw["Horizons"].GetBool() ?? false;

                        // Every live game has Horizons, EDDN treats false as bad data
                        if (_gameVersion?.StartsWith("4.", StringComparison.Ordinal) == true)
                            _horizons = true;

                        if (raw["Odyssey"]?.Type == JTokenType.Boolean)
                            _odyssey = raw["Odyssey"].GetBool() ?? false;

                        string? cmdr = raw["Commander"]?.Value<string>();
                        if (!string.IsNullOrEmpty(cmdr))
                            _commanderName = cmdr;
                        break;
                    case "Commander":
                        string? name = raw["Name"]?.Value<string>();
                        if (!string.IsNullOrEmpty(name))
                            _commanderName = name;
                        break;
                    case "ApproachBody":
                        _planetName = raw["Body"]?.Value<string>();
                        break;
                    case "LeaveBody":
                        _planetName = null;
                        break;
                    case "SupercruiseExit":
                        if (raw["Body"]?.Value<string>() != _planetName)
                            _planetName = null;
                        break;
                    case "Location":
                        // Being near a planet in space also has it as the body
                        _planetName = raw["BodyType"]?.Value<string>() == "Planet"
                            && (raw["Latitude"] is not null || IsPlanetaryStation(raw))
                                ? raw["Body"]?.Value<string>()
                                : null;
                        _starSystem = raw["StarSystem"]?.Value<string>() ?? _starSystem;
                        _systemAddress = raw["SystemAddress"].GetULong() ?? _systemAddress;
                        if (raw["StarPos"] is JArray locPos && locPos.Count == 3)
                            _starPos = (JArray)locPos.DeepClone();

                        if (raw["Docked"].GetBool() == true)
                        {
                            _isDocked = true;
                            _dockedMarketId = raw["MarketID"].GetULong();
                            _dockedStationName = raw["StationName"]?.Value<string>();
                            _dockedStarSystem = _starSystem;
                        }
                        else if (raw["OnFoot"].GetBool() != true)
                        {
                            _isDocked = false;
                            _dockedMarketId = null;
                            _dockedStationName = null;
                            _dockedStarSystem = null;
                        }
                        break;
                    case "Docked":
                        _isDocked = true;
                        _dockedMarketId = raw["MarketID"].GetULong();
                        _dockedStationName = raw["StationName"]?.Value<string>();
                        if (raw["StarSystem"]?.Type == JTokenType.String)
                            _starSystem = raw["StarSystem"]!.Value<string>();
                        ulong? dockedAddress = raw["SystemAddress"].GetULong();
                        if (dockedAddress.HasValue && dockedAddress != _systemAddress)
                        {
                            // Docked has no StarPos, so a missed jump would leave us with the previous system's position
                            _systemAddress = dockedAddress;
                            _starPos = null;
                            _planetName = null;
                        }
                        _dockedStarSystem = _starSystem;
                        break;

                    case "Undocked":
                        _isDocked = false;
                        _dockedMarketId = null;
                        _dockedStationName = null;
                        _dockedStarSystem = null;
                        break;

                    case "FSDJump":
                    case "CarrierJump":
                        _planetName = null;
                        _starSystem = raw["StarSystem"]?.Value<string>() ?? _starSystem;
                        _systemAddress = raw["SystemAddress"].GetULong() ?? _systemAddress;
                        if (raw["StarPos"] is JArray cjPos && cjPos.Count == 3)
                            _starPos = (JArray)cjPos.DeepClone();

                        if (raw["Docked"].GetBool() == true)
                        {
                            _isDocked = true;
                            _dockedMarketId = raw["MarketID"].GetULong();
                            _dockedStationName = raw["StationName"]?.Value<string>();
                        }
                        else
                        {
                            _isDocked = false;
                            _dockedMarketId = null;
                            _dockedStationName = null;
                        }
                        break;
                }
            }
        }

        private static bool IsPlanetaryStation(JObject raw)
            => raw["StationType"]?.Value<string>() is { } stationType && PlanetaryStationTypes.Contains(stationType);

        #region Journal & FSS Schemas
        private void EnqueueJournalEvent(string eventName, JObject raw)
        {
            string? starSystem;
            JArray? starPos;
            ulong? systemAddress;
            string? planetName;
            bool horizons, odyssey;
            string? logMessage = null;
            lock (_stateLock)
            {
                if (string.IsNullOrEmpty(_starSystem) || _starPos is null || _systemAddress is null)
                    return;

                starSystem = _starSystem;
                starPos = (JArray)_starPos.DeepClone();
                systemAddress = _systemAddress;
                planetName = _planetName;
                horizons = _horizons;
                odyssey = _odyssey;
            }

            if (eventName.Equals("Scan", StringComparison.OrdinalIgnoreCase))
                logMessage = $"Scan | {raw["BodyName"]?.Value<string>()}";

            var message = (JObject)raw.DeepClone();
            SanitizeObject(message, stripDisallowedJournalKeys: true);

            if (eventName is "Location" or "FSDJump" or "CarrierJump")
            {
                if (message["StarSystem"] is null || message["StarPos"] is null || message["SystemAddress"] is null)
                    return;

                logMessage = $"{eventName} | {starSystem}";
            }
            else
            {
                // Verify SystemAddress matches current system before injecting cached StarSystem / StarPos
                ulong? eventSysAddr = message["SystemAddress"].GetULong();
                if (eventSysAddr.HasValue && eventSysAddr.Value != systemAddress.Value)
                    return;

                message["StarSystem"] ??= starSystem;
                message["StarPos"] ??= starPos;
                message["SystemAddress"] ??= systemAddress.Value;
            }
            if (eventName is "Docked")
            {
                if (string.IsNullOrEmpty(message["StationName"]?.Value<string>()))
                    return;

                if (!string.IsNullOrEmpty(planetName) && IsPlanetaryStation(raw) && message["Body"] is null)
                {
                    message["Body"] = planetName;
                    message["BodyType"] = "Planet";
                }

                logMessage = $"Docked | {_dockedStationName}";
            }

            message["horizons"] = horizons;
            message["odyssey"] = odyssey;

            if (eventName.Equals("SAASignalsFound", StringComparison.OrdinalIgnoreCase))
            {
                DeduplicateArray(message, "Signals");
                DeduplicateArray(message, "Genuses");

                if (message["Signals"] is JArray array)
                {
                    logMessage = $"SAASignalsFound | {array.Count}";
                }
            }

            EnqueueEnvelope(BuildSchemaUrl("journal/1"), message, null, null, logMessage);
        }

        private static void DeduplicateArray(JObject obj, string propertyName)
        {
            if (obj[propertyName] is not JArray arr || arr.Count <= 1)
                return;

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var unique = new JArray();

            foreach (var item in arr)
            {
                if (seen.Add(item.ToString(Formatting.None)))
                {
                    unique.Add(item);
                }
            }

            obj[propertyName] = unique;
        }

        private void EnqueueCodexEntry(JObject raw)
        {
            string? starSystem;
            JArray? starPos;
            ulong? systemAddress;
            bool horizons, odyssey;

            lock (_stateLock)
            {
                if (string.IsNullOrEmpty(_starSystem) || _starPos is null || _systemAddress is null)
                    return;

                starSystem = _starSystem;
                starPos = (JArray)_starPos.DeepClone();
                systemAddress = _systemAddress;
                horizons = _horizons;
                odyssey = _odyssey;
            }

            var message = (JObject)raw.DeepClone();
            // codexentry/1 allows Latitude, Longitude, VoucherAmount and Traits,
            // so the generic journal key stripping must not be applied here.
            SanitizeObject(message, stripDisallowedJournalKeys: false);

            // Only these two are forbidden by the schema
            message.Remove("IsNewEntry");
            message.Remove("NewTraitsDiscovered");

            ulong? eventSysAddr = message["SystemAddress"].GetULong();
            if (eventSysAddr.HasValue && eventSysAddr.Value != systemAddress.Value)
                return;

            message["System"] ??= starSystem;
            message["StarPos"] ??= starPos;
            message["SystemAddress"] ??= systemAddress.Value;
            message["horizons"] = horizons;
            message["odyssey"] = odyssey;

            if (string.IsNullOrWhiteSpace(message["NearestDestination"]?.Value<string>()))
                message.Remove("NearestDestination");

            // The game can leave these blank, which is bad data for listeners
            foreach (var key in (string[])["System", "Name", "Region", "Category", "SubCategory"])
            {
                if (string.IsNullOrEmpty(message[key]?.Value<string>()))
                    return;
            }

            EnqueueEnvelope(BuildSchemaUrl("codexentry/1"), message, null, null, $"Codex Entry | {message["System"]}");
        }

        private void SendHeldFssSignals()
        {
            List<JObject> toSend;
            lock (_stateLock)
            {
                // Signals for any other system can't be given a position, so they are dropped
                var oldest = DateTime.UtcNow - HeldFssSignalsMaxAge;
                toSend = [.. _heldFssSignals
                    .Where(x => x.HeldAtUtc >= oldest && x.Event["SystemAddress"].GetULong() == _systemAddress)
                    .Select(x => x.Event)];
                _heldFssSignals.Clear();
            }

            foreach (var held in toSend)
                EnqueueFssSignalsDiscovered(held);
        }

        private void EnqueueFssSignalsDiscovered(JObject mergedFssEvent)
        {
            string? starSystem;
            JArray? starPos;
            ulong? trackedSysAddr;
            bool horizons, odyssey;

            ulong? signalSysAddr = mergedFssEvent["SystemAddress"].GetULong();

            lock (_stateLock)
            {
                if (string.IsNullOrEmpty(_starSystem) || _starPos is null || !_systemAddress.HasValue
                    || (signalSysAddr.HasValue && signalSysAddr != _systemAddress))
                {
                    var oldest = DateTime.UtcNow - HeldFssSignalsMaxAge;
                    _heldFssSignals.RemoveAll(x => x.HeldAtUtc < oldest);
                    if (signalSysAddr is > 0)
                        _heldFssSignals.Add((DateTime.UtcNow, mergedFssEvent));
                    return;
                }

                starSystem = _starSystem;
                starPos = (JArray)_starPos.DeepClone();
                trackedSysAddr = _systemAddress;
                horizons = _horizons;
                odyssey = _odyssey;
            }

            if ((mergedFssEvent["Signals"] ?? mergedFssEvent["signals"]) is not JArray rawSignals || rawSignals.Count == 0)
                return;

            ulong sysAddr = signalSysAddr ?? trackedSysAddr.Value;
            if (sysAddr == 0)
                return;

            // Identical signals are kept, a system can have several resource sites of the same type
            var cleanSignals = new JArray();
            foreach (var item in rawSignals.OfType<JObject>())
            {
                string? ussType = item["USSType"]?.Value<string>();
                if (!string.IsNullOrEmpty(ussType) && ussType.Contains("$USS_Type_MissionTarget", StringComparison.OrdinalIgnoreCase))
                    continue;

                var sig = new JObject();
                foreach (var prop in item.Properties())
                {
                    if (prop.Value.Type == JTokenType.Null)
                        continue;

                    if (AllowedFssSignalItemKeys.Contains(prop.Name))
                    {
                        sig[prop.Name] = prop.Value.DeepClone();
                    }
                }

                // Fallback if serialized from C# DateTime property as "Timestamp"
                if (sig["timestamp"] is null && item["Timestamp"] != null)
                {
                    if (item["Timestamp"]!.Type == JTokenType.Date)
                        sig["timestamp"] = item["Timestamp"]!.Value<DateTime>().ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");
                    else
                        sig["timestamp"] = item["Timestamp"]!.DeepClone();
                }

                if (sig["timestamp"] == null && sig["SignalName"] == null)
                {
                    continue;
                }
                if (sig.Count > 0)
                {
                    cleanSignals.Add(sig);
                }
            }

            if (cleanSignals.Count == 0)
                return;

            var firstSignalTs = cleanSignals[0]!["timestamp"]!;
            string timestamp = firstSignalTs.Type == JTokenType.Date
                ? firstSignalTs.Value<DateTime>().ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
                : firstSignalTs.Value<string>() ?? DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

            var message = new JObject
            {
                ["timestamp"] = timestamp,
                ["event"] = "FSSSignalDiscovered",
                ["horizons"] = horizons,
                ["odyssey"] = odyssey,
                ["SystemAddress"] = sysAddr,
                ["StarSystem"] = starSystem,
                ["StarPos"] = starPos,
                ["signals"] = cleanSignals
            };
            EnqueueEnvelope(BuildSchemaUrl("fsssignaldiscovered/1"), message, null, null, $"FSSSignalDiscovered | {cleanSignals.Count} signals");
        }
        private void EnqueueHorizonsOdysseyOnlyEvent(string schemaPath, JObject raw, string? messageOverride)
        {
            bool horizons, odyssey;

            lock (_stateLock)
            {
                horizons = _horizons;
                odyssey = _odyssey;
            }

            var message = (JObject)raw.DeepClone();
            SanitizeObject(message, stripDisallowedJournalKeys: false);

            message["horizons"] = horizons;
            message["odyssey"] = odyssey;

            EnqueueEnvelope(BuildSchemaUrl(schemaPath), message, null, null, messageOverride);
        }

        private void EnqueueFssAllBodiesFound(JObject raw)
        {
            string? starSystem;
            JArray? starPos;
            ulong? systemAddress;
            bool horizons, odyssey;

            lock (_stateLock)
            {
                if (string.IsNullOrEmpty(_starSystem) || _starPos is null || _systemAddress is null)
                    return;

                starSystem = _starSystem;
                starPos = (JArray)_starPos.DeepClone();
                systemAddress = _systemAddress;
                horizons = _horizons;
                odyssey = _odyssey;
            }

            var message = (JObject)raw.DeepClone();
            SanitizeObject(message, stripDisallowedJournalKeys: false);

            ulong? eventSysAddr = message["SystemAddress"].GetULong();
            if (eventSysAddr.HasValue && eventSysAddr.Value != systemAddress.Value)
                return;

            message["horizons"] = horizons;
            message["odyssey"] = odyssey;
            message["SystemName"] ??= starSystem;
            message["StarPos"] ??= starPos;
            message["SystemAddress"] ??= systemAddress.Value;

            EnqueueEnvelope(BuildSchemaUrl("fssallbodiesfound/1"), message);
        }

        private void EnqueueFssDiscoveryScan(JObject raw)
        {
            string? starSystem;
            JArray? starPos;
            ulong? systemAddress;
            bool horizons, odyssey;

            lock (_stateLock)
            {
                if (string.IsNullOrEmpty(_starSystem) || _starPos is null || _systemAddress is null)
                    return;

                starSystem = _starSystem;
                starPos = (JArray)_starPos.DeepClone();
                systemAddress = _systemAddress;
                horizons = _horizons;
                odyssey = _odyssey;
            }

            var message = (JObject)raw.DeepClone();
            SanitizeObject(message, stripDisallowedJournalKeys: false);
            message.Remove("Progress");

            ulong? eventSysAddr = message["SystemAddress"].GetULong();
            if (eventSysAddr.HasValue && eventSysAddr.Value != systemAddress.Value)
                return;

            message["horizons"] = horizons;
            message["odyssey"] = odyssey;
            message["SystemName"] ??= starSystem;
            message["StarPos"] ??= starPos;
            message["SystemAddress"] ??= systemAddress.Value;

            EnqueueEnvelope(BuildSchemaUrl("fssdiscoveryscan/1"), message, null, null, $"FSSDicoveryScan | {message["SystemName"]}");
        }

        private void EnqueueSystemAugmentedEvent(string schemaPath, JObject raw)
        {
            string? starSystem;
            JArray? starPos;
            ulong? systemAddress;
            bool horizons, odyssey;

            lock (_stateLock)
            {
                if (string.IsNullOrEmpty(_starSystem) || _starPos is null || !_systemAddress.HasValue)
                    return;

                starSystem = _starSystem;
                starPos = (JArray)_starPos.DeepClone();
                systemAddress = _systemAddress;
                horizons = _horizons;
                odyssey = _odyssey;
            }

            var message = (JObject)raw.DeepClone();
            SanitizeObject(message, stripDisallowedJournalKeys: false);

            ulong? eventSysAddr = message["SystemAddress"].GetULong();
            if (eventSysAddr.HasValue && eventSysAddr.Value != systemAddress.Value)
                return;

            message["StarSystem"] ??= starSystem;
            message["StarPos"] ??= starPos;
            message["SystemAddress"] ??= systemAddress.Value;
            message["horizons"] = horizons;
            message["odyssey"] = odyssey;

            var system = message["StarSystem"]?.Value<string>();
            string? logMessage = null;
            switch (schemaPath)
            {
                case "approachsettlement/1":
                    logMessage = $"ApproachSettlement | {system}";
                    break;
                case "fssbodysignals/1":
                    logMessage = $"FSSBodySignals | {system}";
                    break;
                case "navbeaconscan/1":
                    logMessage = $"NavBeaconScan | {system}";
                    break;
                case "scanbarycentre/1":
                    logMessage = $"ScanBaryCentre | {system}";
                    break;


            }
            EnqueueEnvelope(BuildSchemaUrl(schemaPath), message, null, null, logMessage);
        }

        private void EnqueueScanOrganic(JObject raw)
        {
            string? starSystem;
            JArray? starPos;
            ulong? systemAddress;
            bool horizons, odyssey;
            var genus = raw["Genus_Localised"]?.Value<string>();
            lock (_stateLock)
            {
                if (string.IsNullOrEmpty(_starSystem) || _starPos is null || !_systemAddress.HasValue)
                    return;

                starSystem = _starSystem;
                starPos = (JArray)_starPos.DeepClone();
                systemAddress = _systemAddress;
                horizons = _horizons;
                odyssey = _odyssey;
            }

            string? scanType = raw["ScanType"]?.Value<string>();
            if (!string.Equals(scanType, "Log", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(scanType, "Sample", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var message = (JObject)raw.DeepClone();
            SanitizeObject(message, stripDisallowedJournalKeys: false);

            // Strip unaccepted properties (additionalProperties: false)
            message.Remove("WasLogged");

            // Rename "SpanshApiBody" -> "BodyID" (required by scanorganic/1)
            if (message["BodyID"] is null && message["Body"] != null)
            {
                message["BodyID"] = message["Body"]!.DeepClone();
            }
            message.Remove("Body");

            if (message["BodyID"] is null)
                return;

            ulong? eventSysAddr = message["SystemAddress"].GetULong();
            if (eventSysAddr.HasValue && eventSysAddr.Value != systemAddress.Value)
                return;

            // Clean up optional Status.json fields if empty
            if (string.IsNullOrWhiteSpace(message["BodyName"]?.Value<string>()))
                message.Remove("BodyName");

            // Drop missing or unset (0,0) coordinates, Status.json had no position
            if (message["Latitude"] is null || message["Longitude"] is null
                || (message["Latitude"]!.Value<double>() == 0 && message["Longitude"]!.Value<double>() == 0))
            {
                message.Remove("Latitude");
                message.Remove("Longitude");
            }

            message["StarSystem"] ??= starSystem;
            message["StarPos"] ??= starPos;
            message["SystemAddress"] ??= systemAddress.Value;
            message["horizons"] = horizons;
            message["odyssey"] = odyssey;

            EnqueueEnvelope(BuildSchemaUrl("scanorganic/1"), message, null, null, $"ScanOrganic | {scanType} | {genus}");
        }


        #endregion

        #region Companion Files (Market, Outfitting, Shipyard, FCMaterials, NavRoute)

        public async Task EnqueueMarketFromFileAsync(string journalDirectory, ulong expectedMarketId, CancellationToken ct = default)
        {
            int sessionId = CurrentSessionId;
            if (!CanUpload()
                || !ValidateDockedMarket(expectedMarketId))
                return;

            await Task.Delay(CompanionFileReadDelay, ct);

            string filePath = Path.Combine(journalDirectory, "Market.json");
            var json = await ReadCompanionJsonValidatedAsync(filePath, expectedMarketId, ct);
            if (!CanStillUpload(sessionId))
                return;

            // An empty list is still sent, it tells listeners a carrier no longer has any orders
            if (json is null || json["Items"] is not JArray items)
                return;

            // Frontier's data doesn't have a carrier's docking access, or its sale orders that are out of stock
            string? dockingAccess = json["CarrierDockingAccess"]?.Value<string>();
            if (string.IsNullOrEmpty(dockingAccess)
                && WasRecentlyUploadedByCapi("commodity/3", expectedMarketId, TimeSpan.FromMinutes(1)))
                return;

            if (!ValidateDockedMarket(expectedMarketId, out string? systemName, out string? stationName, out bool horizons, out bool odyssey))
                return;

            var commodities = new JArray();
            foreach (var item in items.OfType<JObject>())
            {
                // Limpets
                if (item["Category"]?.Value<string>()?.Contains("NonMarketable", StringComparison.OrdinalIgnoreCase) == true)
                    continue;

                string rawName = item["Name"]?.Value<string>() ?? string.Empty;
                string cleanName = StripCommodityAffixes(rawName);
                if (string.IsNullOrEmpty(cleanName) || string.Equals(cleanName, "drones", StringComparison.OrdinalIgnoreCase))
                    continue;

                var entry = new JObject
                {
                    ["name"] = cleanName,
                    ["meanPrice"] = item["MeanPrice"].GetLong() ?? 0,
                    ["buyPrice"] = item["BuyPrice"].GetLong() ?? 0,
                    ["stock"] = item["Stock"].GetLong() ?? 0,
                    ["stockBracket"] = item["StockBracket"].GetInt() ?? 0,
                    ["sellPrice"] = item["SellPrice"].GetLong() ?? 0,
                    ["demand"] = item["Demand"].GetLong() ?? 0,
                    ["demandBracket"] = item["DemandBracket"]?.GetInt() ?? 0
                };

                // Market.json has no StatusFlags array, only Producer/Consumer/Rare booleans
                var statusFlags = new JArray();
                if (item["Producer"].GetBool() == true) statusFlags.Add("Producer");
                if (item["Consumer"].GetBool() == true) statusFlags.Add("Consumer");
                if (item["Rare"].GetBool() == true) statusFlags.Add("Rare");
                if (statusFlags.Count > 0)
                    entry["statusFlags"] = statusFlags;

                commodities.Add(entry);
            }

            var message = new JObject
            {
                ["timestamp"] = ExtractIsoTimestamp(json),
                ["horizons"] = horizons,
                ["odyssey"] = odyssey,
                ["systemName"] = json["StarSystem"]?.Value<string>() ?? systemName,
                ["stationName"] = stationName,
                ["marketId"] = expectedMarketId,
                ["commodities"] = commodities
            };

            if (json["StationType"]?.Value<string>() is { Length: > 0 } stationType)
                message["stationType"] = stationType;

            if (!string.IsNullOrEmpty(dockingAccess))
                message["carrierDockingAccess"] = dockingAccess;

            if (TryMarkPayloadUnique("commodity/3", expectedMarketId, commodities))
            {
                EnqueueEnvelope(BuildSchemaUrl("commodity/3"), message, null, null, $"Market | {message["stationName"]}");
            }
        }

        public async Task EnqueueOutfittingFromFileAsync(string journalDirectory, ulong expectedMarketId, CancellationToken ct = default)
        {
            int sessionId = CurrentSessionId;
            if (!CanUpload()
                || !ValidateDockedMarket(expectedMarketId)
                || WasRecentlyUploadedByCapi("outfitting/2", expectedMarketId, TimeSpan.FromMinutes(10)))
                return;

            await Task.Delay(CompanionFileReadDelay, ct);

            if (WasRecentlyUploadedByCapi("outfitting/2", expectedMarketId, TimeSpan.FromMinutes(10)))
                return;

            string filePath = Path.Combine(journalDirectory, "Outfitting.json");
            var json = await ReadCompanionJsonValidatedAsync(filePath, expectedMarketId, ct);
            if (!CanStillUpload(sessionId))
                return;

            if (json is null || json["Items"] is not JArray items || items.Count == 0)
                return;

            if (!ValidateDockedMarket(expectedMarketId, out string? systemName, out string? stationName, out bool horizons, out bool odyssey))
                return;

            var modules = new JArray();
            var pricedModules = new JArray();
            var seenModules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenIds = new HashSet<long>();

            foreach (var item in items.OfType<JObject>())
            {
                string? sku = item["Name"]?.Value<string>();
                if (string.IsNullOrEmpty(sku) || !IsValidOutfittingModule(sku))
                    continue;

                // Standard EDDN outfitting filter (skip unbuyable/special items if needed) and deduplicate
                if (seenModules.Add(sku))
                {
                    modules.Add(sku);
                }

                if (item["id"].GetLong() is long id && seenIds.Add(id))
                    pricedModules.Add(CreatePricedModule(id, sku, item["BuyPrice"].GetLong(), item["BuyMercCoinsPrice"].GetLong()));
            }

            if (modules.Count == 0)
                return;

            var message = new JObject
            {
                ["timestamp"] = ExtractIsoTimestamp(json),
                ["horizons"] = horizons,
                ["odyssey"] = odyssey,
                ["systemName"] = json["StarSystem"]?.Value<string>() ?? systemName,
                ["stationName"] = stationName,
                ["marketId"] = expectedMarketId,
                ["modules"] = modules
            };

            if (TryMarkPayloadUnique("outfitting/2", expectedMarketId, modules))
            {
                EnqueueEnvelope(BuildSchemaUrl("outfitting/2"), message, null, null, $"Outfitting | {message["stationName"]}");
            }

            EnqueuePricedOutfitting(message, pricedModules, expectedMarketId, null, null, $"Outfitting (Prices) | {stationName}");
        }

        /// <summary>
        /// Sends outfitting/3, which has each module's price in credits and merc coins. A merc coin module has the same
        /// name as the normal one, so it can only be told apart here. Sent as well as outfitting/2, which most listeners still use.
        /// </summary>
        private void EnqueuePricedOutfitting(JObject namesMessage, JArray pricedModules, ulong marketId, string? gameVersion, string? gameBuild, string description)
        {
            if (pricedModules.Count == 0 || !TryMarkPayloadUnique("outfitting/3", marketId, pricedModules))
                return;

            var message = (JObject)namesMessage.DeepClone();
            message["modules"] = pricedModules;
            EnqueueEnvelope(BuildSchemaUrl("outfitting/3"), message, gameVersion, gameBuild, description);
        }

        private static JObject CreatePricedModule(long id, string name, long? buyPrice, long? mercCoins) => new()
        {
            ["id"] = id,
            ["Name"] = name,
            ["BuyPrice"] = buyPrice ?? 0,
            ["BuyMercCoinsPrice"] = mercCoins ?? 0
        };

        public async Task EnqueueShipyardFromFileAsync(string journalDirectory, ulong expectedMarketId, CancellationToken ct = default)
        {
            int sessionId = CurrentSessionId;
            if (!CanUpload()
                || !ValidateDockedMarket(expectedMarketId)
                || WasRecentlyUploadedByCapi("shipyard/2", expectedMarketId, TimeSpan.FromMinutes(10)))
                return;

            await Task.Delay(CompanionFileReadDelay, ct);

            if (WasRecentlyUploadedByCapi("shipyard/2", expectedMarketId, TimeSpan.FromMinutes(10)))
                return;

            string filePath = Path.Combine(journalDirectory, "Shipyard.json");
            var json = await ReadCompanionJsonValidatedAsync(filePath, expectedMarketId, ct);
            if (!CanStillUpload(sessionId))
                return;

            if (json is null || json["PriceList"] is not JArray priceList || priceList.Count == 0)
                return;

            if (!ValidateDockedMarket(expectedMarketId, out string? systemName, out string? stationName, out bool horizons, out bool odyssey))
                return;

            var ships = new JArray();
            var seenShips = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in priceList.OfType<JObject>())
            {
                string? shipType = item["ShipType"]?.Value<string>();
                if (string.IsNullOrEmpty(shipType))
                    continue;

                if (seenShips.Add(shipType))
                    ships.Add(shipType);
            }

            if (ships.Count == 0)
                return;

            var message = new JObject
            {
                ["timestamp"] = ExtractIsoTimestamp(json),
                ["horizons"] = horizons,
                ["odyssey"] = odyssey,
                ["systemName"] = json["StarSystem"]?.Value<string>() ?? systemName,
                ["stationName"] = stationName,
                ["marketId"] = expectedMarketId,
                ["ships"] = ships
            };

            if (TryMarkPayloadUnique("shipyard/2", expectedMarketId, ships))
            {
                EnqueueEnvelope(BuildSchemaUrl("shipyard/2"), message, null, null, $"Shipyard | {message["stationName"]}");
            }
        }

        /// <summary>
        /// Reads FCMaterials.json after the FCMaterials journal event fires and uploads to fcmaterials_journal/1.
        /// Note: CarrierName is required by fcmaterials_journal/1, but must not be sent on fcmaterials_capi/1.
        /// </summary>
        public async Task EnqueueFcMaterialsFromFileAsync(string journalDirectory, ulong expectedMarketId, DateTime eventTimeUtc, CancellationToken ct = default)
        {
            int sessionId = CurrentSessionId;
            if (!CanUpload())
                return;

            string filePath = Path.Combine(journalDirectory, "FCMaterials.json");
            JObject? json = await ReadFcMaterialsJsonAsync(filePath, expectedMarketId, eventTimeUtc, ct).ConfigureAwait(false);
            if (!CanStillUpload(sessionId))
                return;

            if (json is null)
                return;

            bool horizons, odyssey;
            string? dockedStation;
            ulong? dockedMarketId;
            lock (_stateLock)
            {
                horizons = _horizons;
                odyssey = _odyssey;
                dockedStation = _dockedStationName;
                dockedMarketId = _dockedMarketId;
            }

            ulong marketId = json["MarketID"].GetULong() ?? 0;
            string? carrierId = json["CarrierID"]?.Value<string>();
            string? carrierName = json["CarrierName"]?.Value<string>()
                               ?? (dockedMarketId == marketId ? dockedStation : null)
                               ?? carrierId;

            if (string.IsNullOrWhiteSpace(carrierId) || string.IsNullOrWhiteSpace(carrierName))
            {
                return;
            }

            if (json["Items"] is not JArray rawItems)
                return;

            var items = (JArray)rawItems.DeepClone();
            SanitizeObject(items, stripDisallowedJournalKeys: false);

            var message = new JObject
            {
                ["timestamp"] = ExtractIsoTimestamp(json),
                ["event"] = "FCMaterials",
                ["horizons"] = horizons,
                ["odyssey"] = odyssey,
                ["MarketID"] = marketId,
                ["CarrierName"] = carrierName,
                ["CarrierID"] = carrierId,
                ["Items"] = items
            };

            if (TryMarkPayloadUnique("fcmaterials_journal/1", marketId, items))
            {
                EnqueueEnvelope(BuildSchemaUrl("fcmaterials_journal/1"), message, null, null, $"FCMaterials | {message["CarrierName"]}");
            }
        }




        public async Task EnqueueNavRouteFromFileAsync(string journalDirectory, CancellationToken ct = default)
        {
            int sessionId = CurrentSessionId;
            if (!CanUpload())
                return;

            await Task.Delay(CompanionFileReadDelay, ct);

            string filePath = Path.Combine(journalDirectory, "NavRoute.json");
            var json = await ReadJsonFileWithRetryAsync(filePath, ct);
            if (!CanStillUpload(sessionId))
                return;

            if (json is null || json["Route"] is not JArray route || route.Count == 0)
                return;

            bool horizons, odyssey;
            lock (_stateLock)
            {
                horizons = _horizons;
                odyssey = _odyssey;
            }

            var cleanRoute = (JArray)route.DeepClone();
            SanitizeObject(cleanRoute, stripDisallowedJournalKeys: false);

            var message = new JObject
            {
                ["timestamp"] = ExtractIsoTimestamp(json),
                ["event"] = "NavRoute",
                ["horizons"] = horizons,
                ["odyssey"] = odyssey,
                ["Route"] = cleanRoute
            };

            EnqueueEnvelope(BuildSchemaUrl("navroute/1"), message, null, null, $"Nav Route | {cleanRoute.Count} systems");
        }

        #endregion

        #region Raw CAPI JSON Endpoints
        public void EnqueueRawCapiMarket(JObject rawCapiMarket)
        {
            if (!CanUpload())
                return;

            // Support both direct /market root responses and /profile responses nested under lastStarport
            var starport = (rawCapiMarket["lastStarport"] as JObject) ?? rawCapiMarket;
            var lastSystem = rawCapiMarket["lastSystem"] as JObject;

            ulong marketId = starport["id"].GetULong() ?? 0;
            if (marketId == 0 || !ValidateDockedMarket(marketId, out string? dockedSystem, out string? dockedStation, out bool horizons, out bool odyssey))
                return;

            // Only carriers have "orders". Their markets can be emptied, other stations may just not have a market
            if (starport["commodities"] is not JArray rawCommodities
                || (rawCommodities.Count == 0 && starport["orders"] is not JObject))
                return;

            string systemName = lastSystem?["name"]?.Value<string>() ?? dockedSystem ?? string.Empty;
            // Frontier's name can differ from the journal's, "Riches Mineralogic Installation ++" for example
            string stationName = dockedStation ?? starport["name"]?.Value<string>() ?? string.Empty;
            if (string.IsNullOrEmpty(systemName) || string.IsNullOrEmpty(stationName))
                return;

            var commodities = new JArray();
            foreach (var item in rawCommodities.OfType<JObject>())
            {
                string? legality = item["legality"]?.Value<string>();
                string? category = item["categoryname"]?.Value<string>() ?? item["category"]?.Value<string>();

                if (!string.IsNullOrEmpty(legality)
                    || (!string.IsNullOrEmpty(category) && category.Contains("NonMarketable", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                string rawName = item["name"]?.Value<string>() ?? string.Empty;
                string cleanName = StripCommodityAffixes(rawName);
                if (string.IsNullOrEmpty(cleanName) || string.Equals(cleanName, "drones", StringComparison.OrdinalIgnoreCase))
                    continue;

                var entry = new JObject
                {
                    ["name"] = cleanName,
                    ["meanPrice"] = item["meanPrice"].GetLong() ?? 0,
                    ["buyPrice"] = item["buyPrice"].GetLong() ?? 0,
                    ["stock"] = item["stock"].GetLong() ?? 0,
                    ["stockBracket"] = ParseBracket(item["stockBracket"]),
                    ["sellPrice"] = item["sellPrice"].GetLong() ?? 0,
                    ["demand"] = item["demand"].GetLong() ?? 0,
                    ["demandBracket"] = ParseBracket(item["demandBracket"])
                };

                if (item["statusFlags"] is JArray flags && flags.Count > 0)
                    entry["statusFlags"] = new JArray(flags.Distinct(JToken.EqualityComparer));

                commodities.Add(entry);
            }

            string timestamp = rawCapiMarket["timestamp"]?.Value<string>()
                            ?? DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

            var message = new JObject
            {
                ["timestamp"] = timestamp,
                ["horizons"] = horizons,
                ["odyssey"] = odyssey,
                ["systemName"] = systemName,
                ["stationName"] = stationName,
                ["marketId"] = marketId,
                ["commodities"] = commodities
            };

            AddEconomiesAndProhibited(message, starport);

            bool isLegacy;
            lock (_stateLock)
            {
                isLegacy = _isLegacy;
            }
            if (TryMarkPayloadUnique("commodity/3", marketId, commodities))
            {
                string capiVersion = isLegacy ? "CAPI-Legacy-market" : "CAPI-Live-market";
                EnqueueEnvelope(BuildSchemaUrl("commodity/3"), message, capiVersion, "", $"{capiVersion} | {stationName}");
                MarkCapiUploaded("commodity/3", marketId);
            }
        }

        /// <summary>Only Frontier's data has these, they aren't in Market.json.</summary>
        private static void AddEconomiesAndProhibited(JObject message, JObject starport)
        {
            // Both are dictionaries by ID, or an empty list if there are none
            static IEnumerable<JToken>? GetValues(JToken? token) => token switch
            {
                JObject obj => obj.PropertyValues(),
                JArray arr => arr,
                _ => null
            };

            if (GetValues(starport["economies"]) is { } economies)
            {
                message["economies"] = new JArray(economies.OfType<JObject>()
                    .Where(x => !string.IsNullOrEmpty(x["name"]?.Value<string>()) && x["proportion"].GetDouble() is not null)
                    .Select(x => new JObject { ["name"] = x["name"], ["proportion"] = x["proportion"] }));
            }

            if (GetValues(starport["prohibited"]) is { } prohibited)
            {
                message["prohibited"] = new JArray(prohibited
                    .Where(x => x.Type == JTokenType.String)
                    .Select(x => x.Value<string>())
                    .Where(x => !string.IsNullOrEmpty(x))
                    .Distinct());
            }
        }

        public void EnqueueRawCapiFcMaterials(JObject rawCapiMarket)
        {
            if (!CanUpload())
                return;

            var starport = (rawCapiMarket["lastStarport"] as JObject) ?? rawCapiMarket;
            ulong marketId = starport["id"].GetULong() ?? 0;

            if (marketId == 0 || !ValidateDockedMarket(marketId, out _, out _, out bool horizons, out bool odyssey))
                return;

            // CAPI /market returns Fleet Carrier bartender microresources under orders.onfootmicroresources
            if (starport["orders"]?["onfootmicroresources"] is not JObject microResources)
                return;

            string? carrierId = starport["name"]?.Value<string>();
            if (string.IsNullOrWhiteSpace(carrierId))
                return;

            var cleanItems = (JObject)microResources.DeepClone();
            SanitizeObject(cleanItems, stripDisallowedJournalKeys: false);
            RemoveLocNameRecursive(cleanItems);

            string timestamp = rawCapiMarket["timestamp"]?.Value<string>()
                            ?? DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

            var message = new JObject
            {
                ["timestamp"] = timestamp,
                ["event"] = "FCMaterials",
                ["horizons"] = horizons,
                ["odyssey"] = odyssey,
                ["MarketID"] = marketId,
                ["CarrierID"] = carrierId,
                ["Items"] = cleanItems
            };
            bool isLegacy;
            lock (_stateLock)
            {
                isLegacy = _isLegacy;
            }
            if (TryMarkPayloadUnique("fcmaterials_capi/1", marketId, cleanItems))
            {
                string capiVersion = isLegacy ? "CAPI-Legacy-market" : "CAPI-Live-market";
                EnqueueEnvelope(BuildSchemaUrl("fcmaterials_capi/1"), message, capiVersion, "", $"{capiVersion} (FC Materials) | {carrierId}");
            }
        }

        private static void RemoveLocNameRecursive(JToken token)
        {
            if (token is JObject obj)
            {
                obj.Remove("locName");
                foreach (var prop in obj.Properties())
                {
                    RemoveLocNameRecursive(prop.Value);
                }
            }
            else if (token is JArray arr)
            {
                foreach (var item in arr)
                {
                    RemoveLocNameRecursive(item);
                }
            }
        }


        public void EnqueueRawCapiOutfitting(JObject rawCapiShipyard)
        {
            if (!CanUpload())
                return;

            // Support both direct /shipyard root responses and /profile responses nested under lastStarport
            var starport = (rawCapiShipyard["lastStarport"] as JObject) ?? rawCapiShipyard;
            var lastSystem = rawCapiShipyard["lastSystem"] as JObject;

            ulong marketId = starport["id"].GetULong() ?? 0;
            if (marketId == 0 || !ValidateDockedMarket(marketId, out string? dockedSystem, out string? dockedStation, out bool horizons, out bool odyssey))
                return;

            if (starport["modules"] is not JObject modulesObj || !modulesObj.HasValues)
                return;

            string systemName = lastSystem?["name"]?.Value<string>() ?? dockedSystem ?? string.Empty;
            // Frontier's name can differ from the journal's, "Riches Mineralogic Installation ++" for example
            string stationName = dockedStation ?? starport["name"]?.Value<string>() ?? string.Empty;
            if (string.IsNullOrEmpty(systemName) || string.IsNullOrEmpty(stationName))
                return;

            var modules = new JArray();
            var pricedModules = new JArray();
            var seenModules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenIds = new HashSet<long>();

            foreach (var prop in modulesObj.Properties())
            {
                if (prop.Value is not JObject mod)
                    continue;

                string? entitlement = mod["sku"]?.Value<string>();
                if (!string.IsNullOrEmpty(entitlement)
                    && !entitlement.Equals("ELITE_HORIZONS_V_PLANETARY_LANDINGS", StringComparison.OrdinalIgnoreCase)
                    && !entitlement.Equals("ELITE_ODYSSEY", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string? sku = mod["name"]?.Value<string>();
                if (string.IsNullOrEmpty(sku))
                    continue;

                if (!IsValidOutfittingModule(sku))
                    continue;

                if (seenModules.Add(sku))
                {
                    modules.Add(sku);
                }

                if (mod["id"].GetLong() is long id && seenIds.Add(id))
                    pricedModules.Add(CreatePricedModule(id, sku, mod["cost"].GetLong(), (mod["additionalCost"] as JObject)?["mercCoins"].GetLong()));
            }

            if (modules.Count == 0)
                return;

            string timestamp = rawCapiShipyard["timestamp"]?.Value<string>()
                            ?? DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

            var message = new JObject
            {
                ["timestamp"] = timestamp,
                ["horizons"] = horizons,
                ["odyssey"] = odyssey,
                ["systemName"] = systemName,
                ["stationName"] = stationName,
                ["marketId"] = marketId,
                ["modules"] = modules
            };
            bool isLegacy;
            lock (_stateLock)
            {
                isLegacy = _isLegacy;
            }
            string capiVersion = isLegacy ? "CAPI-Legacy-shipyard" : "CAPI-Live-shipyard";
            if (TryMarkPayloadUnique("outfitting/2", marketId, modules))
            {
                EnqueueEnvelope(BuildSchemaUrl("outfitting/2"), message, capiVersion, "", $"{capiVersion} (Outfitting) | {message["stationName"]}");
                MarkCapiUploaded("outfitting/2", marketId);
            }

            EnqueuePricedOutfitting(message, pricedModules, marketId, capiVersion, "", $"{capiVersion} (Outfitting Prices) | {stationName}");
        }

        public void EnqueueRawCapiShipyard(JObject rawCapiShipyard)
        {
            if (!CanUpload())
                return;

            // Support both direct /shipyard root responses and /profile responses nested under lastStarport
            var starport = (rawCapiShipyard["lastStarport"] as JObject) ?? rawCapiShipyard;
            var lastSystem = rawCapiShipyard["lastSystem"] as JObject;

            ulong marketId = starport["id"].GetULong() ?? 0;
            if (marketId == 0 || !ValidateDockedMarket(marketId, out string? dockedSystem, out string? dockedStation, out bool horizons, out bool odyssey))
                return;

            if (starport["ships"] is not JObject shipsObj)
                return;

            string systemName = lastSystem?["name"]?.Value<string>() ?? dockedSystem ?? string.Empty;
            // Frontier's name can differ from the journal's, "Riches Mineralogic Installation ++" for example
            string stationName = dockedStation ?? starport["name"]?.Value<string>() ?? string.Empty;
            if (string.IsNullOrEmpty(systemName) || string.IsNullOrEmpty(stationName))
                return;

            var ships = new JArray();
            var seenShips = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (shipsObj["shipyard_list"] is JObject availableList)
            {
                foreach (var prop in availableList.Properties())
                {
                    string? shipName = prop.Value["name"]?.Value<string>();
                    if (!string.IsNullOrEmpty(shipName) && seenShips.Add(shipName))
                        ships.Add(shipName);
                }
            }

            if (shipsObj["unavailable_list"] is JArray unavailableList)
            {
                foreach (var item in unavailableList.OfType<JObject>())
                {
                    string? shipName = item["name"]?.Value<string>();
                    if (!string.IsNullOrEmpty(shipName) && seenShips.Add(shipName))
                        ships.Add(shipName);
                }
            }

            if (ships.Count == 0)
                return;

            string timestamp = rawCapiShipyard["timestamp"]?.Value<string>()
                            ?? DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

            var message = new JObject
            {
                ["timestamp"] = timestamp,
                ["horizons"] = horizons,
                ["odyssey"] = odyssey,
                ["systemName"] = systemName,
                ["stationName"] = stationName,
                ["marketId"] = marketId,
                ["ships"] = ships
            };
            bool isLegacy;
            lock (_stateLock)
            {
                isLegacy = _isLegacy;
            }
            if (TryMarkPayloadUnique("shipyard/2", marketId, ships))
            {
                string capiVersion = isLegacy ? "CAPI-Legacy-shipyard" : "CAPI-Live-shipyard";
                EnqueueEnvelope(BuildSchemaUrl("shipyard/2"), message, capiVersion, "", $"{capiVersion} | {stationName}");
                MarkCapiUploaded("shipyard/2", marketId);
            }
        }

        #endregion

        #region Validation, File Reading & Deduplication
        private void MarkCapiUploaded(string schema, ulong marketId)
        {
            var now = DateTime.UtcNow;
            foreach (var kvp in _recentCapiUploads)
            {
                if (now - kvp.Value > TimeSpan.FromMinutes(10))
                    _recentCapiUploads.TryRemove(kvp.Key, out _);
            }

            _recentCapiUploads[$"{schema}:{marketId}"] = now;
        }

        private bool WasRecentlyUploadedByCapi(string schema, ulong marketId, TimeSpan window)
        {
            if (_recentCapiUploads.TryGetValue($"{schema}:{marketId}", out DateTime lastCapi) &&
                (DateTime.UtcNow - lastCapi) < window)
            {
                return true;
            }
            return false;
        }
        private bool ValidateDockedMarket(ulong expectedMarketId)
        {
            lock (_stateLock)
            {
                return _isDocked && _dockedMarketId.HasValue && _dockedMarketId.Value == expectedMarketId;
            }
        }

        private bool ValidateDockedMarket(ulong expectedMarketId, out string? systemName, out string? stationName, out bool horizons, out bool odyssey)
        {
            lock (_stateLock)
            {
                horizons = _horizons;
                odyssey = _odyssey;
                systemName = _dockedStarSystem ?? _starSystem;
                stationName = _dockedStationName;

                return _isDocked
                    && _dockedMarketId.HasValue
                    && _dockedMarketId.Value == expectedMarketId
                    && !string.IsNullOrEmpty(systemName)
                    && !string.IsNullOrEmpty(stationName);
            }
        }

        private async Task<JObject?> ReadCompanionJsonValidatedAsync(
            string filePath,
            ulong expectedMarketId,
            CancellationToken ct)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (!ValidateDockedMarket(expectedMarketId))
                    return null;

                var json = await ReadJsonFileWithRetryAsync(filePath, ct);
                if (json != null)
                {
                    ulong? fileMarketId = json["MarketID"].GetULong();
                    if (fileMarketId.HasValue && fileMarketId.Value == expectedMarketId)
                    {
                        return json;
                    }
                }

                await Task.Delay(300, ct);
            }

            return null;
        }

        /// <summary>
        /// Waits for the game to write the file belonging to this journal event. Checking the market id alone
        /// would accept the previous contents when the same carrier's bartender is opened again.
        /// </summary>
        private async Task<JObject?> ReadFcMaterialsJsonAsync(
            string filePath,
            ulong expectedMarketId,
            DateTime eventTimeUtc,
            CancellationToken ct)
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                if (attempt > 0)
                    await Task.Delay(CompanionFileReadDelay, ct).ConfigureAwait(false);

                var json = await ReadJsonFileWithRetryAsync(filePath, ct).ConfigureAwait(false);
                if (json != null
                    && json["MarketID"].GetULong() == expectedMarketId
                    && TryGetTimestampUtc(json, out DateTime fileTimeUtc)
                    && fileTimeUtc >= eventTimeUtc)
                {
                    return json;
                }
            }

            return null;
        }

        private static async Task<JObject?> ReadJsonFileWithRetryAsync(string filePath, CancellationToken ct)
        {
            if (!File.Exists(filePath))
                return null;

            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var reader = new StreamReader(stream, Encoding.UTF8);
                    string content = await reader.ReadToEndAsync(ct);

                    if (!string.IsNullOrWhiteSpace(content))
                        return JObject.Parse(content);
                }
                catch (IOException)
                {
                    // Game is still writing the file
                }
                catch (JsonException)
                {
                    // Partial JSON write
                }

                await Task.Delay(150, ct);
            }

            return null;
        }

        /// <summary>Frontier leaves a bracket blank if the item isn't normally traded there. EDDN wants that kept, it isn't the same as 0.</summary>
        private static JToken ParseBracket(JToken? token)
        {
            if (token?.Type == JTokenType.Integer)
                return token.Value<int>();

            if (token?.Type == JTokenType.String)
            {
                string? text = token.Value<string>();
                if (string.IsNullOrEmpty(text))
                    return string.Empty;

                if (int.TryParse(text, out int parsed))
                    return parsed;
            }

            return 0;
        }

        private static string StripCommodityAffixes(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return string.Empty;

            if (name.StartsWith('$'))
                name = name[1..];

            if (name.EndsWith("_name;", StringComparison.OrdinalIgnoreCase))
                name = name[..^6];
            else if (name.EndsWith(';'))
                name = name[..^1];

            return name.Trim().ToLowerInvariant();
        }

        private bool TryMarkPayloadUnique(string schema, ulong marketId, JToken payloadData)
        {
            string raw = $"{schema}:{marketId}:{payloadData.ToString(Formatting.None)}";
            string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

            var now = DateTime.UtcNow;

            foreach (var kvp in _recentPayloadHashes)
            {
                if (now - kvp.Value > TimeSpan.FromMinutes(10))
                    _recentPayloadHashes.TryRemove(kvp.Key, out _);
            }

            if (_recentPayloadHashes.TryGetValue(hash, out DateTime lastSent) && (now - lastSent) < TimeSpan.FromMinutes(5))
            {
                return false;
            }

            _recentPayloadHashes[hash] = now;
            return true;
        }

        #endregion

        #region Queue & HTTP Worker

        private bool TryMarkMessageUnique(string schemaRef, JObject message)
        {
            var now = DateTime.UtcNow;
            foreach (var kvp in _recentMessageHashes)
            {
                if (now - kvp.Value > TimeSpan.FromHours(1))
                    _recentMessageHashes.TryRemove(kvp.Key, out _);
            }

            string raw = $"{schemaRef}:{message.ToString(Formatting.None)}";
            return _recentMessageHashes.TryAdd(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))), now);
        }

        private void EnqueueEnvelope(string schemaRef, JObject message, string? gameVersionOverride = null, string? gameBuildOverride = null, string? messageOverride = null)
        {
            string uploaderId;
            string gameVersion;
            string gameBuild;

            lock (_stateLock)
            {
                // State was reset by a commander change
                if (string.IsNullOrEmpty(_commanderName))
                    return;

                uploaderId = _commanderName;
                gameVersion = gameVersionOverride ?? _gameVersion ?? string.Empty;
                gameBuild = gameBuildOverride ?? _gameBuild ?? string.Empty;
            }

            if (!TryMarkMessageUnique(schemaRef, message))
                return;

            var header = new JObject
            {
                ["softwareName"] = _softwareName,
                ["softwareVersion"] = _softwareVersion,
                ["uploaderID"] = uploaderId,
                ["gameversion"] = gameVersion,
                ["gamebuild"] = gameBuild
            };

            var envelope = new JObject
            {
                ["$schemaRef"] = schemaRef,
                ["header"] = header,
                ["message"] = message
            };

            string? eventName = messageOverride ?? message["event"]?.Value<string>();

            if (string.IsNullOrEmpty(eventName))
            {
                eventName = schemaRef switch
                {
                    var s when s.Contains("commodity", StringComparison.OrdinalIgnoreCase) => "Market",
                    var s when s.Contains("outfitting", StringComparison.OrdinalIgnoreCase) => "Outfitting",
                    var s when s.Contains("shipyard", StringComparison.OrdinalIgnoreCase) => "Shipyard",
                    var s when s.Contains("fcmaterials", StringComparison.OrdinalIgnoreCase) => "FCMaterials",
                    var s when s.Contains("navroute", StringComparison.OrdinalIgnoreCase) => "NavRoute",
                    var s when s.Contains("approachsettlement", StringComparison.OrdinalIgnoreCase) => "ApproachSettlement",
                    var s when s.Contains("codexentry", StringComparison.OrdinalIgnoreCase) => "CodexEntry",
                    var s when s.Contains("fssallbodiesfound", StringComparison.OrdinalIgnoreCase) => "FSSAllBodiesFound",
                    var s when s.Contains("fssbodysignals", StringComparison.OrdinalIgnoreCase) => "FSSBodySignals",
                    var s when s.Contains("fssdiscoveryscan", StringComparison.OrdinalIgnoreCase) => "FSSDiscoveryScan",
                    var s when s.Contains("fsssignaldiscovered", StringComparison.OrdinalIgnoreCase) => "FSSSignalsDiscovered",
                    var s when s.Contains("navbeaconscan", StringComparison.OrdinalIgnoreCase) => "NavBeaconScan",
                    var s when s.Contains("scanbarycentre", StringComparison.OrdinalIgnoreCase) => "ScanBaryCentre",
                    _ => schemaRef.Split('/').Reverse().Skip(1).FirstOrDefault() ?? "Event"
                };
            }
            string json = envelope.ToString(Formatting.None);

#if DEBUG
            System.Diagnostics.Debug.WriteLine($"[EDDN PAYLOAD] {envelope.ToString(Formatting.Indented)}");
#endif

            // Count first, the worker could finish the item before TryWrite returns
            Interlocked.Increment(ref _pendingCount);
            if (!_uploadQueue.Writer.TryWrite(new EddnQueueItem(eventName, json)))
            {
                Interlocked.Decrement(ref _pendingCount);
            }
        }

        private string BuildSchemaUrl(string schemaPath)
        {
            string baseSchema = $"https://eddn.edcd.io/schemas/{schemaPath}";
            return UseTestSchemas ? $"{baseSchema}/test" : baseSchema;
        }

        private static void SanitizeObject(JToken token, bool stripDisallowedJournalKeys)
        {
            if (token is JObject obj)
            {
                var propsToRemove = obj.Properties()
                    .Where(p => p.Name.EndsWith("_Localised", StringComparison.OrdinalIgnoreCase)
                             || (stripDisallowedJournalKeys && DisallowedJournalKeys.Contains(p.Name)))
                    .Select(p => p.Name)
                    .ToList();

                foreach (string propName in propsToRemove)
                    obj.Remove(propName);

                foreach (var prop in obj.Properties())
                    SanitizeObject(prop.Value, stripDisallowedJournalKeys);
            }
            else if (token is JArray arr)
            {
                foreach (var item in arr)
                    SanitizeObject(item, stripDisallowedJournalKeys);
            }
        }

        public async Task FlushAsync(TimeSpan timeout, CancellationToken ct = default)
        {
            if (Volatile.Read(ref _disposed) != 0 || PendingCount == 0)
                return;

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeout);

            try
            {
                while (Volatile.Read(ref _disposed) == 0 && PendingCount > 0 && !timeoutCts.Token.IsCancellationRequested)
                {
                    await Task.Delay(100, timeoutCts.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // Timeout elapsed or shutdown cancelled
            }
        }

        private async Task ProcessQueueAsync(CancellationToken ct)
        {
            await foreach (var item in _uploadQueue.Reader.ReadAllAsync(ct))
            {
                bool retry = false;
                try
                {
                    retry = !await TryUploadAsync(item, ct);
                }
                finally
                {
                    if (!retry)
                        Interlocked.Decrement(ref _pendingCount);
                }

                // Retried in the background so one failing message doesn't hold up the others
                if (retry)
                    _ = RequeueAfterDelayAsync(item, ct);
            }
        }

        /// <returns>False if the upload should be retried later.</returns>
        private async Task<bool> TryUploadAsync(EddnQueueItem item, CancellationToken ct)
        {
            string failure;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, EddnUploadUrl);
                request.Content = CreateGzipContent(item.Payload);
                using var response = await _httpClient.SendAsync(request, ct);

                if (response.IsSuccessStatusCode)
                {
                    _appLog.Activity(LogCategory, $"Sent {item.Description}");
                    LogPayload(item, "Sent");
                    return true;
                }

                int statusCode = (int)response.StatusCode;
                if (statusCode is >= 400 and < 500 and not 408 and not 429)
                {
                    string errorBody = await response.Content.ReadAsStringAsync(ct);
                    if (errorBody.Length > 1000)
                        errorBody = errorBody[..1000] + "...";

                    _appLog.Error(LogCategory, $"Gateway rejected {item.Description} ({statusCode}): {errorBody}");
                    LogPayload(item, $"Rejected ({statusCode}): {errorBody}");
                    return true;
                }

                failure = $"Gateway returned HTTP {statusCode}";
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return true;
            }
            catch (Exception ex)
            {
                failure = $"Upload error ({ex.Message})";
            }

            LogPayload(item, $"Failed: {failure}");

            if (item.Attempt >= MaxUploadAttempts)
            {
                _appLog.Error(LogCategory, $"{failure} for {item.Description}, giving up after {item.Attempt} attempts");
                return true;
            }

            _appLog.Warn(LogCategory, $"{failure} for {item.Description}, retrying in {RetryDelay.TotalSeconds:0}s...");
            return false;
        }

        [System.Diagnostics.Conditional("DEBUG")]
        private void LogPayload(EddnQueueItem item, string result)
        {
            try
            {
                // One JSON object per line
                var now = DateTime.UtcNow;
                var line = new JObject
                {
                    ["loggedAt"] = now.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture),
                    ["result"] = result,
                    ["attempt"] = item.Attempt,
                    ["description"] = item.Description,
                    ["payload"] = new JRaw(item.Payload)
                };

                Directory.CreateDirectory(PayloadLogDirectory);
                File.AppendAllText(Path.Combine(PayloadLogDirectory, $"eddn-{now:yyyy-MM-dd}.jsonl"),
                    line.ToString(Formatting.None) + Environment.NewLine);
            }
            catch (Exception ex)
            {
                // Never let debug logging affect uploads
                System.Diagnostics.Debug.WriteLine($"[EDDN PAYLOAD LOG] {ex.Message}");
            }
        }

        private async Task RequeueAfterDelayAsync(EddnQueueItem item, CancellationToken ct)
        {
            try
            {
                await Task.Delay(RetryDelay, ct).ConfigureAwait(false);
                if (_uploadQueue.Writer.TryWrite(item with { Attempt = item.Attempt + 1 }))
                    return;
            }
            catch (OperationCanceledException)
            {
                // Shutting down
            }

            Interlocked.Decrement(ref _pendingCount);
        }


        private static ByteArrayContent CreateGzipContent(string json)
        {
            byte[] rawBytes = Encoding.UTF8.GetBytes(json);
            using var ms = new MemoryStream();
            using (var gzip = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
            {
                gzip.Write(rawBytes, 0, rawBytes.Length);
            }

            var content = new ByteArrayContent(ms.ToArray());
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
            content.Headers.ContentEncoding.Add("gzip");
            return content;
        }

        private int _disposed;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            _uploadQueue.Writer.TryComplete();
            _cts.Cancel();

            try
            {
                await _workerTask.ConfigureAwait(false);
            }
            catch
            {
                // Ignore shutdown cancellation
            }

            _cts.Dispose();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            _uploadQueue.Writer.TryComplete();
            _cts.Cancel();
            _cts.Dispose();
        }
        #endregion

        private static bool TryGetTimestampUtc(JObject json, out DateTime timestampUtc)
        {
            var token = json["timestamp"];
            if (token?.Type == JTokenType.Date)
            {
                timestampUtc = token.Value<DateTime>().ToUniversalTime();
                return true;
            }

            timestampUtc = default;
            return token?.Type == JTokenType.String
                && DateTime.TryParse(token.Value<string>(), System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal,
                    out timestampUtc);
        }

        private static string ExtractIsoTimestamp(JObject json)
        {
            if (!TryGetTimestampUtc(json, out DateTime timestampUtc))
                timestampUtc = DateTime.UtcNow;

            return timestampUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
        }

    }
}
