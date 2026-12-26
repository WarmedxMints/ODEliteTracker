using EliteJournalReader;
using EliteJournalReader.Events;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Exploration.Statistics;
using ODEliteTracker.Services.GalacticRegion;
using ODExobiology;
using ODMVVM.Helpers;
using System.Reflection;

namespace ODEliteTracker.Services
{
    /// <summary>
    /// Adds up exploration events for the statistics tab. Events can be added in any order, and more can be added after building.
    /// Not thread safe.
    /// </summary>
    public sealed class ExplorationStatisticsBuilder
    {
        private const int RecordLength = 25;
        private const double StandardGravity = 9.81;
        private const double HighGravity = 2;
        private const double HighEccentricity = 0.9;

        public static IReadOnlyList<JournalTypeEnum> EventTypes { get; } =
        [
            JournalTypeEnum.Location,
            JournalTypeEnum.FSDJump,
            JournalTypeEnum.CarrierJump,
            JournalTypeEnum.JetConeBoost,
            JournalTypeEnum.Scan,
            JournalTypeEnum.SAAScanComplete,
            JournalTypeEnum.SAASignalsFound,
            JournalTypeEnum.FSSBodySignals,
            JournalTypeEnum.FSSDiscoveryScan,
            JournalTypeEnum.FSSAllBodiesFound,
            JournalTypeEnum.ApproachBody,
            JournalTypeEnum.Touchdown,
            JournalTypeEnum.Disembark,
            JournalTypeEnum.ScanOrganic,
            JournalTypeEnum.CodexEntry,
            JournalTypeEnum.SellExplorationData,
            JournalTypeEnum.MultiSellExplorationData,
            JournalTypeEnum.SellOrganicData,
        ];

        // Most sought after first
        private static readonly PlanetClass[] planetOrder =
        [
            PlanetClass.EarthlikeBody,
            PlanetClass.WaterWorld,
            PlanetClass.AmmoniaWorld,
            PlanetClass.HighMetalContentBody,
            PlanetClass.MetalRichBody,
            PlanetClass.RockyBody,
            PlanetClass.RockyIceBody,
            PlanetClass.IcyBody,
            PlanetClass.GasGiantWithWaterBasedLife,
            PlanetClass.GasGiantWithAmmoniaBasedLife,
            PlanetClass.WaterGiantWithLife,
            PlanetClass.WaterGiant,
            PlanetClass.HeliumRichGasGiant,
            PlanetClass.HeliumGasGiant,
            PlanetClass.SudarskyClassIGasGiant,
            PlanetClass.SudarskyClassIIGasGiant,
            PlanetClass.SudarskyClassIIIGasGiant,
            PlanetClass.SudarskyClassIVGasGiant,
            PlanetClass.SudarskyClassVGasGiant,
        ];

        private sealed class SystemRecord(ulong address)
        {
            public ulong Address { get; } = address;
            public string Name { get; set; } = string.Empty;
            public SystemPosition? Position { get; set; }
            public string Region { get; set; } = "Unknown";
            public DateTime? Visited { get; set; }
            public DateTime? FullyScanned { get; set; }
            public int BodyCount { get; set; }
            public DateTime BodyCountTime { get; set; }
        }

        private sealed class BodyRecord(ulong address, int bodyId)
        {
            public ulong Address { get; } = address;
            public int BodyId { get; } = bodyId;
            public string Name { get; set; } = string.Empty;
            /// <summary>The first scan, which has what was known before the commander got there.</summary>
            public ScanEvent.ScanEventArgs? Scan { get; set; }
            /// <summary>The same, but can be from before the start.</summary>
            public ScanEvent.ScanEventArgs? FirstScan { get; set; }
            /// <summary>Whether someone had mapped it, each time that was different.</summary>
            public List<(DateTime Time, bool WasMapped)> MappedBefore { get; } = [];
            public DateTime? Mapped { get; set; }
            public bool IsEfficient { get; set; }
            public DateTime? Landed { get; set; }
            public DateTime? Walked { get; set; }
            public int Biological { get; set; }
            public int Geological { get; set; }
            public DateTime SignalsTime { get; set; }
        }

        private sealed record BiologyRecord(ulong Address, int BodyId, string Genus, string Species, string Variant, string GenusCodex, string SpeciesCodex, DateTime Time, bool IsFirstLogged, bool WasLogged);
        private sealed record CodexRecord(ulong Address, string SystemName, string Name, string Category, DateTime Time, bool IsNew);
        private sealed record JumpRecord(ulong Address, double Distance, DateTime Time);
        private sealed record ScannedBody(BodyRecord Record, ScanEvent.ScanEventArgs Scan, StatisticLocation Location, double Gravity, long SaleValue)
        {
            public bool IsStar => Scan.StarType != StarType.Unknown;
            public bool IsPlanet => Scan.PlanetClass != PlanetClass.Unknown;
        }

        private readonly Dictionary<ulong, SystemRecord> systems = [];
        private readonly Dictionary<(ulong, int), BodyRecord> bodies = [];
        private readonly Dictionary<(ulong, int, string), BiologyRecord> biology = [];
        private readonly Dictionary<(ulong, long), CodexRecord> codex = [];
        private readonly List<JumpRecord> jumps = [];
        private int boosts;
        private long cartoSold;
        private long biologySold;

        #region Reading events
        /// <summary>Leaves out the parts of a scan that nothing here needs, which are most of it.</summary>
        private sealed class ScanContractResolver : DefaultContractResolver
        {
            private static readonly HashSet<string> notNeeded =
            [
                nameof(ScanEvent.ScanEventArgs.Materials),
                nameof(ScanEvent.ScanEventArgs.AtmosphereComposition),
                nameof(ScanEvent.ScanEventArgs.Composition),
            ];

            protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization memberSerialization)
            {
                var property = base.CreateProperty(member, memberSerialization);
                property.Ignored |= notNeeded.Contains(member.Name);
                return property;
            }
        }

        private static readonly JsonSerializerSettings scanSettings = new() { ContractResolver = new ScanContractResolver() };

        /// <summary>
        /// Reads an event from the journal, or gives null if it wouldn't be counted. Safe to use from many threads.
        /// There can be a hundred thousand scans, so they are read the quickest way.
        /// </summary>
        public static JournalEventArgs? Read(JournalTypeEnum type, string json)
        {
            try
            {
                return type switch
                {
                    JournalTypeEnum.Scan => IsWantedScan(json) ? JsonConvert.DeserializeObject<ScanEvent.ScanEventArgs>(json, scanSettings) : null,
                    _ => JournalWatcher.GetEventData(json),
                };
            }
            catch (Exception)
            {
                // One bad entry shouldn't stop the rest
                return null;
            }
        }

        /// <summary>
        /// A nav beacon hands over every body of a populated system, which isn't exploring. Belts and barycentres have no class.
        /// </summary>
        private static bool IsWantedScan(string json)
            => !json.Contains("\"ScanType\":\"NavBeacon", StringComparison.Ordinal)
            && (json.Contains("\"PlanetClass\":", StringComparison.Ordinal) || json.Contains("\"StarType\":", StringComparison.Ordinal));
        #endregion

        #region Adding events
        public void Add(JournalEventArgs? args)
        {
            switch (args)
            {
                case LocationEvent.LocationEventArgs location: AddLocation(location); break;
                case FSDJumpEvent.FSDJumpEventArgs jump: AddJump(jump); break;
                case CarrierJumpEvent.CarrierJumpEventArgs jump: Visit(jump.SystemAddress, jump.StarSystem, jump.StarPos, jump.Timestamp); break;
                case JetConeBoostEvent.JetConeBoostEventArgs: boosts++; break;
                case ScanEvent.ScanEventArgs scan: AddScan(scan, true); break;
                case SAAScanCompleteEvent.SAAScanCompleteEventArgs map: AddMapping(map); break;
                case SAASignalsFoundEvent.SAASignalsFoundEventArgs signals:
                    AddSignals(signals.SystemAddress, signals.BodyID, signals.BodyName, signals.Timestamp, signals.Signals?.Select(x => (x.Type, x.Count)));
                    break;
                case FSSBodySignalsEvent.FSSBodySignalsEventArgs signals:
                    AddSignals(signals.SystemAddress, signals.BodyID, signals.BodyName, signals.Timestamp, signals.Signals?.Select(x => (x.Type, x.Count)));
                    break;
                case FSSDiscoveryScanEvent.FSSDiscoveryScanEventArgs honk: AddHonk(honk); break;
                case FSSAllBodiesFoundEvent.FSSAllBodiesFoundEventArgs all: AddAllFound(all); break;
                case ApproachBodyEvent.ApproachBodyEventArgs approach: NameBody(approach.SystemAddress, (int)approach.BodyID, approach.StarSystem, approach.Body); break;
                case TouchdownEvent.TouchdownEventArgs touchdown: AddTouchdown(touchdown); break;
                case DisembarkEvent.DisembarkEventArgs disembark: AddDisembark(disembark); break;
                case ScanOrganicEvent.ScanOrganicEventArgs organic: AddOrganic(organic); break;
                case CodexEntryEvent.CodexEntryEventArgs entry: AddCodex(entry); break;
                case SellExplorationDataEvent.SellExplorationDataEventArgs sale: cartoSold += sale.TotalEarnings; break;
                case MultiSellExplorationDataEvent.MultiSellExplorationDataEventArgs sale: cartoSold += sale.TotalEarnings; break;
                case SellOrganicDataEvent.SellOrganicDataEventArgs sale: biologySold += sale.BioData?.Sum(x => (long)x.Value + x.Bonus) ?? 0; break;
            }
        }

        /// <summary>
        /// Adds something from before the start. It isn't counted, but later events can be about the same system and don't have its name.
        /// </summary>
        public void AddEarlier(JournalEventArgs? args)
        {
            switch (args)
            {
                case LocationEvent.LocationEventArgs location:
                    Name(location.SystemAddress, location.StarSystem, location.StarPos);
                    if (location.BodyType == BodyType.Planet)
                        NameBody(location.SystemAddress, location.BodyID, location.StarSystem, location.Body);
                    break;
                case FSDJumpEvent.FSDJumpEventArgs jump: Name(jump.SystemAddress, jump.StarSystem, jump.StarPos); break;
                case CarrierJumpEvent.CarrierJumpEventArgs jump: Name(jump.SystemAddress, jump.StarSystem, jump.StarPos); break;
                case ScanEvent.ScanEventArgs scan: AddScan(scan, false); break;
                case ApproachBodyEvent.ApproachBodyEventArgs approach: Add(approach); break;
                case FSSDiscoveryScanEvent.FSSDiscoveryScanEventArgs honk:
                    var system = GetSystem(honk.SystemAddress, honk.SystemName);
                    system.BodyCount = honk.BodyCount;
                    break;
            }
        }

        private SystemRecord GetSystem(ulong address, string? name)
        {
            if (!systems.TryGetValue(address, out var system))
                systems[address] = system = new(address);
            if (system.Name.Length == 0 && !string.IsNullOrEmpty(name))
                system.Name = name;
            return system;
        }

        private BodyRecord GetBody(ulong address, int bodyId, string? name)
        {
            if (!bodies.TryGetValue((address, bodyId), out var body))
                bodies[(address, bodyId)] = body = new(address, bodyId);
            if (body.Name.Length == 0 && !string.IsNullOrEmpty(name))
                body.Name = name;
            return body;
        }

        private BodyRecord NameBody(ulong address, int bodyId, string? systemName, string? name)
        {
            GetSystem(address, systemName);
            return GetBody(address, bodyId, name);
        }

        private void Visit(ulong address, string name, SystemPosition position, DateTime time)
        {
            var system = Name(address, name, position);
            system.Visited = Earliest(system.Visited, time);
        }

        private SystemRecord Name(ulong address, string name, SystemPosition position)
        {
            var system = GetSystem(address, name);
            if (system.Position is null)
            {
                system.Position = position;
                var region = RegionMap.FindRegion(position.X, position.Z);
                if (region.Id > 0)
                    system.Region = region.Name;
            }
            return system;
        }

        private void AddLocation(LocationEvent.LocationEventArgs location)
        {
            Visit(location.SystemAddress, location.StarSystem, location.StarPos, location.Timestamp);
            // The only place it is named when logging in on the ground
            if (location.BodyType == BodyType.Planet)
                NameBody(location.SystemAddress, location.BodyID, location.StarSystem, location.Body);
        }

        private void AddJump(FSDJumpEvent.FSDJumpEventArgs jump)
        {
            Visit(jump.SystemAddress, jump.StarSystem, jump.StarPos, jump.Timestamp);
            // A taxi's jumps aren't the commander's own flying
            if (!jump.Taxi && !jump.Multicrew)
                jumps.Add(new(jump.SystemAddress, jump.JumpDist, jump.Timestamp));
        }

        private void AddScan(ScanEvent.ScanEventArgs scan, bool isCounted)
        {
            if (scan.StarType == StarType.Unknown && scan.PlanetClass == PlanetClass.Unknown)
                return;

            var body = NameBody(scan.SystemAddress, scan.BodyID, scan.StarSystem, scan.BodyName);
            if (body.FirstScan is null || scan.Timestamp < body.FirstScan.Timestamp)
                body.FirstScan = scan;
            if (isCounted && (body.Scan is null || scan.Timestamp < body.Scan.Timestamp))
                body.Scan = scan;
            if (!body.MappedBefore.Exists(x => x.WasMapped == scan.WasMapped && x.Time <= scan.Timestamp))
                body.MappedBefore.Add((scan.Timestamp, scan.WasMapped));
        }

        private void AddMapping(SAAScanCompleteEvent.SAAScanCompleteEventArgs map)
        {
            // Rings are probed for hotspots with the same event
            if (map.BodyName?.EndsWith(" Ring", StringComparison.Ordinal) != false)
                return;

            var body = GetBody(map.SystemAddress, map.BodyID, map.BodyName);
            if (body.Mapped is { } mapped && mapped <= map.Timestamp)
                return;
            body.Mapped = map.Timestamp;
            body.IsEfficient = map.ProbesUsed <= map.EfficiencyTarget;
        }

        private void AddSignals(ulong address, int bodyId, string? name, DateTime time, IEnumerable<(string Type, int Count)>? signals)
        {
            if (signals is null || name?.EndsWith(" Ring", StringComparison.Ordinal) == true)
                return;

            var body = GetBody(address, bodyId, name);
            foreach (var (type, count) in signals)
            {
                if (type == "$SAA_SignalType_Biological;")
                    body.Biological = Math.Max(body.Biological, count);
                else if (type == "$SAA_SignalType_Geological;")
                    body.Geological = Math.Max(body.Geological, count);
                else
                    continue;

                body.SignalsTime = body.SignalsTime == default || time < body.SignalsTime ? time : body.SignalsTime;
            }
        }

        private void AddHonk(FSSDiscoveryScanEvent.FSSDiscoveryScanEventArgs honk)
        {
            var system = GetSystem(honk.SystemAddress, honk.SystemName);
            system.BodyCount = honk.BodyCount;
            system.BodyCountTime = honk.Timestamp;
            if (honk.Progress >= 1)
                system.FullyScanned = Earliest(system.FullyScanned, honk.Timestamp);
        }

        private void AddAllFound(FSSAllBodiesFoundEvent.FSSAllBodiesFoundEventArgs all)
        {
            var system = GetSystem(all.SystemAddress, all.SystemName);
            system.FullyScanned = Earliest(system.FullyScanned, all.Timestamp);
        }

        private void AddTouchdown(TouchdownEvent.TouchdownEventArgs touchdown)
        {
            // The ship lands itself when it is called, and that says nothing about where the commander has been
            if (!touchdown.OnPlanet || touchdown.Taxi || touchdown.Multicrew || !touchdown.PlayerControlled)
                return;

            var body = NameBody(touchdown.SystemAddress, touchdown.BodyID, touchdown.StarSystem, touchdown.Body);
            body.Landed = Earliest(body.Landed, touchdown.Timestamp);
        }

        private void AddDisembark(DisembarkEvent.DisembarkEventArgs disembark)
        {
            if (!disembark.OnPlanet || disembark.OnStation)
                return;

            var body = NameBody(disembark.SystemAddress, (int)disembark.BodyID, disembark.StarSystem, disembark.Body);
            body.Walked = Earliest(body.Walked, disembark.Timestamp);
        }

        private void AddOrganic(ScanOrganicEvent.ScanOrganicEventArgs organic)
        {
            // The third sample, which is the one that can be sold
            if (organic.ScanType != OrganicScanStage.Analyse || string.IsNullOrEmpty(organic.Species))
                return;

            var key = (organic.SystemAddress, organic.Body, organic.Species);
            if (biology.TryGetValue(key, out var known) && known.Time <= organic.Timestamp)
                return;

            GetBody(organic.SystemAddress, organic.Body, organic.BodyName);
            var names = ExoData.GetNames(organic.Variant);
            // The journal only says whether it was logged since then
            var isFirst = organic.Timestamp > PatchDates.Type11PatchDate && !organic.WasLogged;

            biology[key] = new(organic.SystemAddress, organic.Body,
                               names?.Genus ?? organic.Genus_Localised ?? organic.Genus ?? "Unknown",
                               names?.Species ?? organic.Species_Localised ?? organic.Species,
                               names?.Variant ?? organic.Variant_Localised ?? string.Empty,
                               organic.Genus ?? string.Empty, organic.Species, organic.Timestamp, isFirst, organic.WasLogged);
        }

        private void AddCodex(CodexEntryEvent.CodexEntryEventArgs entry)
        {
            var key = (entry.SystemAddress, entry.EntryID);
            codex.TryGetValue(key, out var known);

            codex[key] = new(entry.SystemAddress, entry.System ?? string.Empty,
                             entry.Name_Localised ?? entry.Name ?? string.Empty,
                             entry.SubCategory_Localised ?? entry.SubCategory ?? "Other",
                             known is not null && known.Time < entry.Timestamp ? known.Time : entry.Timestamp,
                             entry.IsNewEntry || known?.IsNew == true);
        }

        private static DateTime Earliest(DateTime? known, DateTime time) => known is { } value && value < time ? value : time;
        #endregion

        #region Building
        public ExplorationStatistics Build(Temperature temperatureUnit)
        {
            var scanned = bodies.Values.Where(x => x.Scan is not null)
                                       .Select(CreateScanned)
                                       .OrderByDescending(x => x.Location.Time)
                                       .ToList();
            var planets = scanned.Where(x => x.IsPlanet).ToList();
            var stars = scanned.Where(x => x.IsStar).ToList();

            // What is there to be discovered is the star at the arrival point
            var firsts = stars.Where(x => x.Scan.DistanceFromArrivalLs == 0 && x.Location.IsFirstDiscovered).Select(x => x.Record.Address).ToHashSet();
            var visited = systems.Values.Where(x => x.Visited is not null)
                                        .OrderByDescending(x => x.Visited)
                                        .Select(x => (Record: x, Location: CreateLocation(x, firsts.Contains(x.Address))))
                                        .ToList();
            var life = biology.Values.OrderByDescending(x => x.Time).Select(x => (Record: x, Location: CreateLocation(x))).ToList();

            return new()
            {
                Tiles = CreateTiles(planets, stars, visited.ConvertAll(x => x.Location), life.ConvertAll(x => x.Location)),
                Planets = CreatePlanets(planets),
                Stars = CreateStars(stars),
                Biology = CreateBiology(life),
                Systems = CreateSystems(visited),
                Notable = CreateNotable(planets),
                Records = CreateRecords(planets, stars, visited, temperatureUnit),
                Codex = CreateCodex(),
            };
        }

        /// <summary>What each scanned body is likely to sell for, without building the rest.</summary>
        public IEnumerable<(ulong Address, int BodyId, string SystemName, long Value)> GetBodyValues()
            => bodies.Values.Where(x => x.Scan is not null)
                            .Select(x => (x.Address, x.BodyId, GetSystemName(x.Address), CreateScanned(x).SaleValue));

        /// <summary>What each biological sample is worth, by the journal's ID of the species.</summary>
        public IEnumerable<(ulong Address, int BodyId, string Species, long Value)> GetOrganicValues()
            => biology.Values.Select(x => (x.Address, x.BodyId, x.SpeciesCodex, CreateLocation(x).Value));

        private string GetSystemName(ulong address) => systems.TryGetValue(address, out var system) && system.Name.Length > 0 ? system.Name : Loc.Get("Unknown System");

        private string GetBodyName(BodyRecord body) => body.Name.Length > 0 ? body.Name : Loc.Format($"{GetSystemName(body.Address)} (body {body.BodyId})");

        private static bool IsTerraformable(ScanEvent.ScanEventArgs scan)
            => scan.TerraformState is TerraformState.Terraformable or TerraformState.Terraforming or TerraformState.Terraformed;

        /// <summary>Bodies of the bubble say they are mapped but not discovered.</summary>
        private static bool WasDiscovered(ScanEvent.ScanEventArgs scan) => scan.WasMapped || scan.WasDiscovered;

        private static bool WasMapped(BodyRecord body)
        {
            // Mapping a body scans it again in the same second, before or after. Later scans say it is mapped because of us
            var limit = (body.Mapped ?? DateTime.MinValue).AddMinutes(1);
            var before = body.MappedBefore.Where(x => x.Time <= limit).ToList();
            // Scans can disagree, and the game doesn't pay for being first if any of them said it was mapped
            return before.Count > 0 ? before.Exists(x => x.WasMapped) : body.MappedBefore.MinBy(x => x.Time).WasMapped;
        }

        private ScannedBody CreateScanned(BodyRecord body)
        {
            var scan = body.Scan!;
            var isStar = scan.StarType != StarType.Unknown;
            var isFirst = !WasDiscovered(scan);
            var wasMapped = !isStar && WasMapped(body);
            var isMapped = !isStar && body.Mapped is not null;

            var value = isStar
                ? MathsHelpers.GetBodyValue(scan.Timestamp, scan.StarType, PlanetClass.Unknown, scan.StellarMass, null, false, false, false, false, false, false)
                : MathsHelpers.GetBodyValue(scan.Timestamp, StarType.Unknown, scan.PlanetClass, null, scan.MassEM, !isFirst, wasMapped, IsTerraformable(scan), true, isMapped, isMapped && body.IsEfficient);

            var saleValue = MathsHelpers.GetSaleValue(scan.Timestamp, scan.StarType, isStar ? PlanetClass.Unknown : scan.PlanetClass, scan.StellarMass, scan.MassEM, !isFirst, wasMapped, IsTerraformable(scan), true, isMapped, isMapped && body.IsEfficient, true);

            return new(body, scan, new()
            {
                SystemAddress = body.Address,
                SystemName = GetSystemName(body.Address),
                BodyName = GetBodyName(body),
                Detail = isStar ? GetStarDetail(scan) : GetPlanetName(scan.PlanetClass),
                Time = scan.Timestamp,
                Value = value,
                IsTerraformable = IsTerraformable(scan),
                IsMapped = isMapped,
                IsFirstDiscovered = isFirst,
                IsFirstMapped = isMapped && !wasMapped,
            }, (scan.SurfaceGravity ?? 0) / StandardGravity, saleValue);
        }

        private static string GetStarDetail(ScanEvent.ScanEventArgs scan)
        {
            var mass = Loc.Format($"{scan.StellarMass:N2} solar masses");
            return scan.StarType is StarType.H or StarType.N or StarType.SupermassiveBlackHole
                ? mass
                : $"{scan.StarType.ToString().Split('_')[0]}{scan.Subclass} {scan.Luminosity}, {mass}";
        }

        private static StatisticLocation CreateLocation(SystemRecord system, bool isFirst) => new()
        {
            SystemAddress = system.Address,
            SystemName = system.Name,
            Detail = system.BodyCount switch
            {
                < 1 => system.Region,
                1 => $"{system.Region}, {Loc.Get("1 body")}",
                _ => $"{system.Region}, {Loc.Format($"{system.BodyCount:N0} bodies")}",
            },
            Time = system.Visited!.Value,
            IsFirstDiscovered = isFirst,
            IsFullyScanned = system.FullyScanned is not null,
        };

        private StatisticLocation CreateLocation(BiologyRecord life)
        {
            var body = bodies[(life.Address, life.BodyId)];
            var value = OrganicValues.GetOrganicInfo(life.SpeciesCodex, life.Species, life.Time).Value;
            // Before then a first was a body nobody had mapped, see OrganicScanItem.Bonus
            var hasBonus = life.Time > PatchDates.Type11PatchDate ? !life.WasLogged : body.MappedBefore.Count > 0 && !WasMapped(body);

            return new()
            {
                SystemAddress = life.Address,
                SystemName = GetSystemName(life.Address),
                BodyName = GetBodyName(body),
                Detail = life.Variant.Length > 0 && !life.Variant.Contains(life.Species) ? $"{GetSpeciesName(life)} - {life.Variant}" : life.Variant.Length > 0 ? life.Variant : GetSpeciesName(life),
                Time = life.Time,
                Value = !hasBonus ? value : life.Time < OrganicValues.NewPriceDate ? value * 2L : value * 5L,
                IsFirstLogged = life.IsFirstLogged,
            };
        }

        private static string GetSpeciesName(BiologyRecord life)
            => life.Species.StartsWith(life.Genus, StringComparison.Ordinal) ? life.Species : $"{life.Genus} {life.Species}";

        private List<StatisticTile> CreateTiles(List<ScannedBody> planets, List<ScannedBody> stars, List<StatisticLocation> visited, List<StatisticLocation> life)
        {
            var scanned = planets.Count + stars.Count;
            var mapped = planets.Count(x => x.Location.IsMapped);
            var firsts = planets.Count(x => x.Location.IsFirstDiscovered) + stars.Count(x => x.Location.IsFirstDiscovered);
            var terraformable = planets.Where(x => x.Location.IsTerraformable).ToList();
            var landed = bodies.Values.Count(x => x.Landed is not null || x.Walked is not null);
            var full = systems.Values.Count(x => x.FullyScanned is not null);

            return
            [
                new(Loc.Get("Systems Visited"), $"{visited.Count:N0}", Loc.Format($"{visited.Count(x => x.IsFirstDiscovered):N0} first discovered")),
                new(Loc.Get("Systems Fully Scanned"), $"{full:N0}", Loc.Format($"{systems.Values.Where(x => x.Visited is not null).Select(x => x.Region).Distinct().Count():N0} regions visited")),
                new(Loc.Get("Distance Jumped"), $"{jumps.Sum(x => x.Distance):N0} ly", Loc.Format($"{jumps.Count:N0} jumps, {boosts:N0} jet cone boosts")),
                new(Loc.Get("Bodies Scanned"), $"{scanned:N0}", Loc.Format($"{firsts:N0} first discovered")),
                new(Loc.Get("Bodies Mapped"), $"{mapped:N0}", Loc.Format($"{planets.Count(x => x.Location.IsFirstMapped):N0} first mapped")),
                new(Loc.Get("Terraformable"), $"{terraformable.Count:N0}", Loc.Format($"{terraformable.Count(x => x.Location.IsMapped):N0} mapped")),
                new(Loc.Get("Bodies Landed On"), $"{landed:N0}", Loc.Format($"{bodies.Values.Count(IsFirstFootfall):N0} first footfalls")),
                new(Loc.Get("Biologicals Analysed"), $"{life.Count:N0}", Loc.Format($"{life.Count(x => x.IsFirstLogged):N0} first logged")),
                new(Loc.Get("Species Found"), $"{biology.Values.Select(x => x.SpeciesCodex).Distinct().Count():N0}", Loc.Format($"{biology.Values.Select(x => x.GenusCodex).Distinct().Count():N0} genera")),
                new(Loc.Get("Codex Entries"), $"{codex.Count:N0}", Loc.Format($"{codex.Values.Count(x => x.IsNew):N0} new to you")),
                new(Loc.Get("Estimated Carto Value"), $"{planets.Sum(x => x.SaleValue) + stars.Sum(x => x.SaleValue):N0} cr", Loc.Format($"{cartoSold:N0} cr sold")),
                new(Loc.Get("Estimated Exo Value"), $"{life.Sum(x => x.Value):N0} cr", Loc.Format($"{biologySold:N0} cr sold")),
            ];
        }

        /// <summary>The journal only says whether anyone had been there since then.</summary>
        private static bool IsFirstFootfall(BodyRecord body)
            => body.Walked is not null && body.FirstScan is { } scan && scan.Timestamp > PatchDates.Type11PatchDate && !scan.WasFootfalled && !WasDiscoveredAndSettled(scan);

        /// <summary>Bodies of the bubble say nobody has been there either.</summary>
        private static bool WasDiscoveredAndSettled(ScanEvent.ScanEventArgs scan) => scan.WasMapped && !scan.WasDiscovered;

        private static List<StatisticRow> CreatePlanets(List<ScannedBody> planets)
        {
            var rows = CreateAll(Loc.Get("All Planets"), planets.ConvertAll(x => x.Location));
            rows.AddRange(planets.GroupBy(x => x.Scan.PlanetClass)
                                 .OrderBy(x => Array.IndexOf(planetOrder, x.Key) is >= 0 and var index ? index : int.MaxValue)
                                 .Select(x => new StatisticRow($"{x.Key}", GetPlanetName(x.Key), [.. x.Select(y => y.Location)])));
            return rows;
        }

        /// <summary>Short enough for the columns.</summary>
        private static string GetPlanetName(PlanetClass type) => type switch
        {
            PlanetClass.HighMetalContentBody => Loc.Get("High Metal Content"),
            PlanetClass.GasGiantWithWaterBasedLife => Loc.Get("Gas Giant, Water Life"),
            PlanetClass.GasGiantWithAmmoniaBasedLife => Loc.Get("Gas Giant, Ammonia Life"),
            PlanetClass.SudarskyClassIGasGiant => Loc.Get("Class I Gas Giant"),
            PlanetClass.SudarskyClassIIGasGiant => Loc.Get("Class II Gas Giant"),
            PlanetClass.SudarskyClassIIIGasGiant => Loc.Get("Class III Gas Giant"),
            PlanetClass.SudarskyClassIVGasGiant => Loc.Get("Class IV Gas Giant"),
            PlanetClass.SudarskyClassVGasGiant => Loc.Get("Class V Gas Giant"),
            _ => type.GetText(),
        };

        private static List<StatisticRow> CreateStars(List<ScannedBody> stars)
        {
            var rows = CreateAll(Loc.Get("All Stars"), stars.ConvertAll(x => x.Location));
            rows.AddRange(stars.GroupBy(x => GetStarGroup(x.Scan.StarType))
                               .OrderBy(x => x.Min(y => y.Scan.StarType))
                               .Select(x => new StatisticRow(x.Key, x.Key, [.. x.Select(y => y.Location)])));
            return rows;
        }

        /// <summary>Kinds that explorers count as one. The list says exactly which each one is.</summary>
        private static string GetStarGroup(StarType type) => type switch
        {
            StarType.TTS => Loc.Get("T Tauri Star"),
            StarType.AeBe => Loc.Get("Herbig Ae/Be Star"),
            >= StarType.W and <= StarType.WO => Loc.Get("Wolf-Rayet Star"),
            >= StarType.CS and <= StarType.S => Loc.Get("Carbon Star"),
            >= StarType.D and <= StarType.DX => Loc.Get("White Dwarf"),
            _ => type.GetText(),
        };

        private static List<StatisticRow> CreateBiology(List<(BiologyRecord Record, StatisticLocation Location)> life)
        {
            var rows = CreateAll(Loc.Get("All Biologicals"), life.ConvertAll(x => x.Location));
            foreach (var genus in life.GroupBy(x => x.Record.GenusCodex).OrderBy(x => x.First().Record.Genus, StringComparer.CurrentCultureIgnoreCase))
            {
                rows.Add(new(genus.Key, genus.First().Record.Genus, [.. genus.Select(x => x.Location)]));
                rows.AddRange(genus.GroupBy(x => x.Record.SpeciesCodex)
                                   .OrderBy(x => x.First().Record.Species, StringComparer.CurrentCultureIgnoreCase)
                                   .Select(x => new StatisticRow($"{genus.Key}|{x.Key}", GetShortSpecies(x.First().Record), [.. x.Select(y => y.Location)]) { IsChild = true }));
            }
            return rows;
        }

        private static string GetShortSpecies(BiologyRecord life)
            => life.Species.StartsWith(life.Genus + " ", StringComparison.Ordinal) ? life.Species[(life.Genus.Length + 1)..] : life.Species;

        private static List<StatisticRow> CreateSystems(List<(SystemRecord Record, StatisticLocation Location)> visited)
        {
            var rows = CreateAll(Loc.Get("All Systems"), visited.ConvertAll(x => x.Location));
            rows.AddRange(visited.GroupBy(x => x.Record.Region)
                                 .OrderByDescending(x => x.Count())
                                 .Select(x => new StatisticRow(x.Key, x.Key, [.. x.Select(y => y.Location)])));
            return rows;
        }

        private List<StatisticRow> CreateNotable(List<ScannedBody> planets)
        {
            var rows = new List<StatisticRow>();

            Add(Loc.Later("Landable"), x => x.Scan.Landable, null);
            Add(Loc.Later("Landable With Atmosphere"), x => x.Scan.Landable && HasAtmosphere(x.Scan), x => x.Scan.AtmosphereType.GetText());
            Add(Loc.Later("Landable With Rings"), x => x.Scan.Landable && HasRings(x.Scan), GetRings);
            Add(Loc.Later("Landable High Gravity"), x => x.Scan.Landable && x.Gravity >= HighGravity, x => $"{x.Gravity:N2} g");
            Add(Loc.Later("Volcanic"), x => x.Scan.Volcanism != Volcanism.None, null);
            Add(Loc.Later("Biological Signals"), x => x.Record.Biological > 0, x => Loc.Format($"{x.Record.Biological:N0} biological"));
            Add(Loc.Later("Geological Signals"), x => x.Record.Geological > 0, x => Loc.Format($"{x.Record.Geological:N0} geological"));
            Add(Loc.Later("Ringed"), x => HasRings(x.Scan), GetRings);
            Add(Loc.Later("Ringed Earthlike, Water or Ammonia"), x => HasRings(x.Scan) && IsWorld(x.Scan.PlanetClass), null);
            Add(Loc.Later("Moon of a Moon"), x => IsNestedMoon(x.Scan), null);
            Add(Loc.Later("Highly Eccentric Orbit"), x => x.Scan.Eccentricity >= HighEccentricity, x => Loc.Format($"Eccentricity {x.Scan.Eccentricity:N4}"));
            AddBodies(Loc.Later("Landed On"), x => Earliest(x.Landed, x.Walked));
            AddBodies(Loc.Later("First Footfall"), x => IsFirstFootfall(x) ? x.Walked : null);
            return rows;

            void Add(string name, Func<ScannedBody, bool> isMatch, Func<ScannedBody, string>? getDetail)
            {
                List<StatisticLocation> found = [.. planets.Where(isMatch).Select(x => getDetail is null ? x.Location : x.Location.With($"{x.Location.Detail}, {getDetail(x)}"))];
                if (found.Count > 0)
                    rows.Add(new(name, Loc.Get(name), found));
            }

            // These can be on bodies scanned before the start
            void AddBodies(string name, Func<BodyRecord, DateTime?> getTime)
            {
                List<StatisticLocation> found = [.. bodies.Values.Select(x => (Body: x, Time: getTime(x)))
                                                                 .Where(x => x.Time is not null)
                                                                 .OrderByDescending(x => x.Time)
                                                                 .Select(x => new StatisticLocation
                                                                 {
                                                                     SystemAddress = x.Body.Address,
                                                                     SystemName = GetSystemName(x.Body.Address),
                                                                     BodyName = GetBodyName(x.Body),
                                                                     Detail = x.Body.FirstScan is { } scan ? GetPlanetName(scan.PlanetClass) : string.Empty,
                                                                     Time = x.Time!.Value,
                                                                 })];
                if (found.Count > 0)
                    rows.Add(new(name, Loc.Get(name), found));
            }

            static DateTime? Earliest(DateTime? one, DateTime? other) => one is null ? other : other is null || one < other ? one : other;
        }

        private static bool HasAtmosphere(ScanEvent.ScanEventArgs scan) => scan.AtmosphereType is not AtmosphereClass.None and not AtmosphereClass.Unknown;
        private static bool HasRings(ScanEvent.ScanEventArgs scan) => scan.Rings?.Any(x => x.Name?.EndsWith(" Ring", StringComparison.Ordinal) == true) == true;
        private static bool IsWorld(PlanetClass type) => type is PlanetClass.EarthlikeBody or PlanetClass.WaterWorld or PlanetClass.AmmoniaWorld;
        private static bool IsNestedMoon(ScanEvent.ScanEventArgs scan) => scan.Parents?.Count(x => x.Type == ParentType.Planet) >= 2;
        private static string GetRings(ScannedBody body)
        {
            var count = body.Scan.Rings.Count(x => x.Name?.EndsWith(" Ring", StringComparison.Ordinal) == true);
            return count == 1 ? Loc.Get("1 ring") : Loc.Format($"{count:N0} rings");
        }

        private List<StatisticRow> CreateRecords(List<ScannedBody> planets, List<ScannedBody> stars, List<(SystemRecord Record, StatisticLocation Location)> visited, Temperature temperatureUnit)
        {
            var rows = new List<StatisticRow>();
            var landable = planets.Where(x => x.Scan.Landable).ToList();

            Add(Loc.Later("Longest Jump"), jumps, x => x.Distance, true, x => $"{x.Distance:N2} ly", x => new()
            {
                SystemAddress = x.Address,
                SystemName = GetSystemName(x.Address),
                Time = x.Time,
            });
            Add(Loc.Later("Furthest From Sol"), visited, x => GetDistance(x.Record), true, x => $"{GetDistance(x.Record):N0} ly", x => x.Location);
            Add(Loc.Later("Most Bodies in a System"), visited.Where(x => x.Record.BodyCount > 0), x => x.Record.BodyCount, true, x => $"{x.Record.BodyCount:N0}", x => x.Location);
            AddBody(Loc.Later("Most Valuable Body"), planets, x => x.Location.Value, true, x => $"{x.Location.Value:N0} cr");
            AddBody(Loc.Later("Most Biological Signals"), planets.Where(x => x.Record.Biological > 0), x => x.Record.Biological, true, x => $"{x.Record.Biological:N0}");
            AddBody(Loc.Later("Highest Gravity"), planets, x => x.Gravity, true, x => $"{x.Gravity:N2} g");
            AddBody(Loc.Later("Highest Gravity Landable"), landable, x => x.Gravity, true, x => $"{x.Gravity:N2} g");
            AddBody(Loc.Later("Lowest Gravity Landable"), landable, x => x.Gravity, false, x => $"{x.Gravity:N3} g");
            AddBody(Loc.Later("Hottest Planet"), planets.Where(HasTemperature), x => x.Scan.SurfaceTemperature!.Value, true, GetTemperature);
            AddBody(Loc.Later("Coldest Planet"), planets.Where(HasTemperature), x => x.Scan.SurfaceTemperature!.Value, false, GetTemperature);
            AddBody(Loc.Later("Largest Planet"), planets, x => x.Scan.Radius, true, GetRadius);
            AddBody(Loc.Later("Smallest Planet"), planets.Where(x => x.Scan.Radius > 0), x => x.Scan.Radius, false, GetRadius);
            AddBody(Loc.Later("Shortest Year"), planets.Where(x => x.Scan.OrbitalPeriod > 0), x => x.Scan.OrbitalPeriod, false, x => FormatPeriod(x.Scan.OrbitalPeriod));
            AddBody(Loc.Later("Longest Year"), planets.Where(x => x.Scan.OrbitalPeriod > 0), x => x.Scan.OrbitalPeriod, true, x => FormatPeriod(x.Scan.OrbitalPeriod));
            AddBody(Loc.Later("Shortest Day"), planets.Where(HasDay), x => Math.Abs(x.Scan.RotationPeriod!.Value), false, x => FormatPeriod(Math.Abs(x.Scan.RotationPeriod!.Value)));
            AddBody(Loc.Later("Furthest From Arrival"), planets.Concat(stars), x => x.Scan.DistanceFromArrivalLs, true, x => $"{x.Scan.DistanceFromArrivalLs:N0} ls");
            AddBody(Loc.Later("Heaviest Star"), stars, x => x.Scan.StellarMass ?? 0, true, x => Loc.Format($"{x.Scan.StellarMass:N2} solar masses"));
            AddBody(Loc.Later("Largest Star"), stars, x => x.Scan.Radius, true, x => Loc.Format($"{x.Scan.Radius / 695_500_000:N2} solar radii"));
            AddBody(Loc.Later("Hottest Star"), stars.Where(HasTemperature), x => x.Scan.SurfaceTemperature!.Value, true, GetTemperature);
            AddBody(Loc.Later("Coldest Star"), stars.Where(HasTemperature), x => x.Scan.SurfaceTemperature!.Value, false, GetTemperature);
            return rows;

            void AddBody(string name, IEnumerable<ScannedBody> from, Func<ScannedBody, double> getValue, bool highest, Func<ScannedBody, string> format)
                => Add(name, from, getValue, highest, format, x => x.Location);

            void Add<T>(string name, IEnumerable<T> from, Func<T, double> getValue, bool highest, Func<T, string> format, Func<T, StatisticLocation> getLocation)
            {
                var sorted = highest ? from.OrderByDescending(getValue) : from.OrderBy(getValue);
                var found = sorted.Take(RecordLength).ToList();
                if (found.Count > 0)
                    rows.Add(new(name, Loc.Get(name), found.ConvertAll(x => getLocation(x).With(format(x)))) { Text = format(found[0]) });
            }

            static double GetDistance(SystemRecord system) => system.Position is { } x ? Math.Sqrt((x.X * x.X) + (x.Y * x.Y) + (x.Z * x.Z)) : 0;
            static bool HasTemperature(ScannedBody x) => x.Scan.SurfaceTemperature > 0;
            static bool HasDay(ScannedBody x) => !x.Scan.TidalLock && x.Scan.RotationPeriod is { } period && period != 0;
            static string GetRadius(ScannedBody x) => Loc.Format($"{x.Scan.Radius / 1000:N0} km radius");
            string GetTemperature(ScannedBody x) => temperatureUnit switch
            {
                Temperature.Celsius => $"{x.Scan.SurfaceTemperature - 273.15:N0} °C",
                Temperature.Fahrenheit => $"{((x.Scan.SurfaceTemperature - 273.15) * 9 / 5) + 32:N0} °F",
                _ => $"{x.Scan.SurfaceTemperature:N0} K",
            };
        }

        private static string FormatPeriod(double seconds) => seconds switch
        {
            < 3600 => Loc.Format($"{seconds / 60:N1} minutes"),
            < 86400 => Loc.Format($"{seconds / 3600:N1} hours"),
            < 86400 * 365.25 * 2 => Loc.Format($"{seconds / 86400:N1} days"),
            _ => Loc.Format($"{seconds / 86400 / 365.25:N0} years"),
        };

        private List<StatisticRow> CreateCodex()
        {
            var entries = codex.Values.OrderByDescending(x => x.Time).Select(x => (Record: x, Location: new StatisticLocation
            {
                SystemAddress = x.Address,
                SystemName = x.SystemName.Length > 0 ? x.SystemName : GetSystemName(x.Address),
                Detail = x.Name,
                Time = x.Time,
            })).ToList();

            var rows = CreateAll(Loc.Get("All Entries"), entries.ConvertAll(x => x.Location));
            var added = entries.Where(x => x.Record.IsNew).Select(x => x.Location).ToList();
            if (added.Count > 0)
                rows.Add(new("New", Loc.Get("New to You"), added));
            rows.AddRange(entries.GroupBy(x => x.Record.Category)
                                 .OrderBy(x => x.Key, StringComparer.CurrentCultureIgnoreCase)
                                 .Select(x => new StatisticRow($"c|{x.Key}", x.Key, [.. x.Select(y => y.Location)])));
            return rows;
        }

        private static List<StatisticRow> CreateAll(string name, IReadOnlyList<StatisticLocation> locations)
            => locations.Count > 0 ? [new("All", name, locations)] : [];
        #endregion
    }
}
