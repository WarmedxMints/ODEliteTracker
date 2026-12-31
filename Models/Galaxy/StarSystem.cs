using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Extensions;
using ODEliteTracker.Services.GalacticRegion;
using ODJournalDatabase.JournalManagement;

namespace ODEliteTracker.Models.Galaxy
{
    public enum StarSystemSource
    {
        Unknown,
        Spansh,
        EDSM,
        Route,
        FSDTarget,
        Location,
        CarrierJump,
        FSDJump,
    }
    public class StarSystem
    {
        public StarSystem(FSDTargetEvent.FSDTargetEventArgs e)
        {
            Address = e.SystemAddress;
            Name = e.Name;
            StarType = e.StarClass;
            var pos = RegionMap.FindRegionForBoxel(Address);
            Position = new(pos.X, pos.Y, pos.Z);
            Region = pos.Region;
            Source = StarSystemSource.FSDTarget;
        }

        /// <summary>Only has the name and address, so the position is approximate until a Location or FSDJump event</summary>
        public StarSystem(SupercruiseEntryEvent.SupercruiseEntryEventArgs evt)
        {
            Address = evt.SystemAddress;
            Name = evt.StarSystem;
            var pos = RegionMap.FindRegionForBoxel(Address);
            Position = new(pos.X, pos.Y, pos.Z);
            Region = pos.Region;
            Source = StarSystemSource.FSDTarget;
        }

        public StarSystem(LocationEvent.LocationEventArgs evt)
        {
            Name = evt.StarSystem;
            Address = evt.SystemAddress;
            Position = new(evt.StarPos);
            ControllingPower = evt.ControllingPower;
            PowerState = evt.PowerplayState;
            ControllingFaction = evt.SystemFaction?.Name;
            SystemAllegiance = evt.SystemAllegiance;
            Security = string.IsNullOrEmpty(evt.SystemSecurity_Localised) ? evt.SystemSecurity : evt.SystemSecurity_Localised;
            FactionCount = evt.Factions?.Count ?? 0;
            Region = RegionMap.FindRegion(Position);
            Source = StarSystemSource.Location;
            SystemVisits = 1;
        }

        public StarSystem(FSDJumpEvent.FSDJumpEventArgs evt)
        {
            Name = evt.StarSystem;
            Address = evt.SystemAddress;
            Position = new(evt.StarPos);
            ControllingPower = evt.ControllingPower;
            PowerState = evt.PowerplayState;
            ControllingFaction = evt.SystemFaction?.Name;
            SystemAllegiance = evt.SystemAllegiance;
            Security = string.IsNullOrEmpty(evt.SystemSecurity_Localised) ? evt.SystemSecurity : evt.SystemSecurity_Localised;
            FactionCount = evt.Factions?.Count ?? 0;
            Region = RegionMap.FindRegion(Position);
            Source = StarSystemSource.FSDJump;
            SystemVisits = 1;
        }

        public StarSystem(CarrierJumpEvent.CarrierJumpEventArgs evt)
        {
            Name = evt.StarSystem;
            Address = evt.SystemAddress;
            Position = new(evt.StarPos);
            ControllingPower = evt.ControllingPower;
            PowerState = evt.PowerplayState;
            ControllingFaction = evt.SystemFaction?.Name;
            SystemAllegiance = evt.SystemAllegiance;
            Security = string.IsNullOrEmpty(evt.SystemSecurity_Localised) ? evt.SystemSecurity : evt.SystemSecurity_Localised;
            FactionCount = evt.Factions?.Count ?? 0;
            Region = RegionMap.FindRegion(Position);
            Source = StarSystemSource.CarrierJump;
            SystemVisits = 1;
        }

        public StarSystem(SystemInRoute evt)
        {
            Name = evt.StarSystem;
            Address = evt.SystemAddress;
            Position = new(evt.StarPos);
            StarType = evt.StarClass;
            Region = RegionMap.FindRegion(Position);
            Source = StarSystemSource.Route;
        }

        /// <summary>For a system that nothing else is known about, so the position is approximate.</summary>
        public StarSystem(ulong address, string name)
        {
            Address = address;
            Name = name;
            var pos = RegionMap.FindRegionForBoxel(Address);
            Position = new(pos.X, pos.Y, pos.Z);
            Region = pos.Region;
            Source = StarSystemSource.FSDTarget;
        }

        /// <summary>For looking at a system the user may never have been to.</summary>
        public StarSystem(Spansh.SpanshSystem system)
        {
            Name = system.Name;
            Address = system.Id64;
            Position = new(system.Coords);
            SystemAllegiance = system.Allegiance;
            Security = system.Security;
            ControllingFaction = system.ControllingFaction?.Name;
            Region = RegionMap.FindRegion(Position);
            KnownToApi = true;
        }

        public string Name { get; private set; }
        public ulong Address { get; private set; }
        public Position Position { get; private set; }
        private StarType starType;
        public StarType StarType
        {
            get
            {
                if (starType == StarType.Unknown)
                {
                    var mainStar = Bodies.Where(x => x.Value.StarType != StarType.Unknown).OrderBy(x => x.Key).FirstOrDefault();
                    if (mainStar.Value != null)
                    {
                        starType = mainStar.Value.StarType;
                    }
                }

                return starType;
            }
            set => starType = value;
        }
        public GalacticRegion Region { get; private set; }
        public string? ControllingPower { get; private set; }
        public PowerplayState PowerState { get; private set; }
        public string? ControllingFaction { get; private set; }
        public string? SystemAllegiance { get; private set; }
        public string? Security { get; private set; }
        public SystemBodyCollection Bodies { get; } = new();
        public int FactionCount { get; private set; }
        public int DiscoveredBodyCount { get; internal set; }
        public int KnownBodyCount { get; internal set; }
        public int ApiBodyCount { get; internal set; }
        public bool AllBodiesFound { get; set; }
        public StarSystemSource Source { get; private set; }
        public uint SystemVisits { get; private set; }
        internal bool KnownToApi { get; set; }
        public int UnsoldCount => Bodies.Count(x => x.Value.ScanState >= ScanState.Fss && x.Value.BodyDataState == DataState.Unsold);
        public bool HasScannedExo => Bodies.Any(x => x.Value.HasScannedExo);
        public bool HasUnsoldExo(DateTime dateTime) => Bodies.Any(x => x.Value.HasUnsoldExo(dateTime));
        public bool HasSoldExo => Bodies.Any(x => x.Value.HasSoldExo);
        public bool HasLostExo => Bodies.Any(x => x.Value.HasLostExo);
        public DateTime LastAPICheck { get; internal set; }

        public void UpdateSystem(StarSystem system)
        {
            if (Source == StarSystemSource.FSDTarget)
                Position = new(system.Position);
            SystemVisits += system.SystemVisits;
            Source = system.Source;
            Region = RegionMap.FindRegion(Position);
            ControllingPower = system.ControllingPower;
            PowerState = system.PowerState;
            ControllingFaction = system.ControllingFaction;
            SystemAllegiance = system.SystemAllegiance;
            Security = system.Security;
            FactionCount = system.FactionCount;
        }

        internal bool DataChanged(StarSystem other)
        {
            if (other == null)
                return false;

            var ret = other.Source > Source
                || FactionCount != other.FactionCount
                || !string.Equals(ControllingPower, other.ControllingPower)
                || PowerState != other.PowerState
                || !string.Equals(SystemAllegiance, other.SystemAllegiance)
                || !string.Equals(Security, other.Security)
                || Bodies.Count < other.Bodies.Count;

            if (!ret)
            {
                //if the data hasn't changed update the visit count
                SystemVisits += other.SystemVisits;
            }
            return ret;
        }

        internal void AddBody(SystemBody body)
        {
            if (Bodies.ContainsKey(body.BodyId))
            {
                return;
            }

            Bodies.TryAdd(body.BodyId, body);
        }

        internal (SystemBody body, bool updated, bool added, bool shouldNotify) AddBody(ScanEvent.ScanEventArgs scan, bool odyssey)
        {
            if (Bodies.TryGetValue(scan.BodyID, out var body))
            {
                var notify = body.ScanState < ScanState.Fss;
                body.UpdateFromScan(scan, odyssey);
                return (body, true, false, notify && body.IsPlanet);
            }

            var newBody = new SystemBody(scan, this, odyssey);
            var added = Bodies.TryAdd(scan.BodyID, newBody);
            return (newBody, false, added, added && newBody.IsPlanet);
        }

        internal (bool added, SystemBody body) AddBody(ScanBaryCentreEvent.ScanBaryCentreEventArgs scan)
        {
            if (Bodies.TryGetValue(scan.BodyID, out var body))
            {
                return (false, body);
            }

            var newBody = new SystemBody(scan, this);
            return (Bodies.TryAdd(scan.BodyID, newBody), newBody);

        }

        internal (SystemBody body, bool added, bool updated, bool shouldNotify, bool shouldCheckPredictions) AddBody(FSSBodySignalsEvent.FSSBodySignalsEventArgs fssBodySignals)
        {
            if (Bodies.TryGetValue(fssBodySignals.BodyID, out var body))
            {
                var nofity = body.ScanState == ScanState.Fss;
                body.UpdateSignals(fssBodySignals);
                body.SetScanState(ScanState.FssBodySignals);
                return (body, false, true, nofity, nofity && body.BioSignalCount > 0);
            }
            var newBody = new SystemBody(fssBodySignals, this);
            var added = Bodies.TryAdd(newBody.BodyId, newBody);
            return (newBody, added, false, false, false);
        }

        internal (SystemBody body, bool updated, bool added) AddBody(SAAScanCompleteEvent.SAAScanCompleteEventArgs saaScan)
        {
            if (Bodies.TryGetValue(saaScan.BodyID, out var body))
            {
                body.SetScanState(ScanState.Dss);
                body.EfficientMapped = saaScan.ProbesUsed <= saaScan.EfficiencyTarget;
                return (body, true, false);
            }

            var newBody = new SystemBody(saaScan, this);
            var added = Bodies.TryAdd(newBody.BodyId, newBody);
            return (newBody, false, added);
        }

        internal (SystemBody body, bool updated, bool added, bool shouldCheckPredictions) AddBody(SAASignalsFoundEvent.SAASignalsFoundEventArgs saaSignals)
        {
            if (Bodies.TryGetValue(saaSignals.BodyID, out var body))
            {
                var fss = body.ScanState == ScanState.Fss;
                body.UpdateSignals(saaSignals);
                return (body, true, false, fss && body.BioSignalCount > 0);
            }

            var newBody = new SystemBody(saaSignals, this);
            var added = Bodies.TryAdd(newBody.BodyId, newBody);
            return (newBody, false, added, false);
        }

        internal bool UpdateFromNavRoute(SystemInRoute routeSys)
        {
            var systemUpdated = false;
            if (Source == StarSystemSource.FSDTarget)
            {
                Position = new Position(routeSys.StarPos);
                Source = StarSystemSource.Route;
                systemUpdated = true;
            }
            if (starType == StarType.Unknown)
            {
                starType = routeSys.StarClass;
                systemUpdated = true;
            }
            return systemUpdated;
        }

        internal (bool systemUpdated, bool bodiesUpdated) UpdateFromSpanshDump(Spansh.SpanshSystem system)
        {
            var systemUpdated = false;
            var bodiesupdated = false;
            //Update the postition data as it may be wrong
            if (Source == StarSystemSource.FSDTarget)
            {
                Position = new Position(system.Coords);
                Source = StarSystemSource.Spansh;
                systemUpdated = true;
            }
            KnownToApi = system.BodyCount > 0;
            foreach (var body in system.Bodies)
            {
                if (Bodies.ContainsKey(body.BodyId))
                {
                    continue;
                }

                Bodies.TryAdd(body.BodyId, new SystemBody(body, this));
                bodiesupdated = true;
            }
            return (systemUpdated, bodiesupdated);
        }

        internal (bool systemUpdated, bool bodiesUpdated) UpdateFromSpansh(Spansh.SpanshStarSystem system)
        {
            var systemUpdated = false;
            var bodiesupdated = false;
            //Update the postition data as it may be wrong
            if (Source == StarSystemSource.FSDTarget)
            {
                Position = new Position(system.X, system.Y, system.Z);
                Source = StarSystemSource.Spansh;
                systemUpdated = true;
            }
            var knownToApi = system.Bodies.Count > 0;
            if (knownToApi != KnownToApi)
            {
                KnownToApi = knownToApi;
                systemUpdated = true;
            }
            KnownBodyCount = system.Bodies.Count;
            ApiBodyCount = system.BodyCount;
            if (KnownBodyCount != DiscoveredBodyCount)
            {
                systemUpdated = true;
            }
            foreach (var body in system.Bodies)
            {
                if (Bodies.TryGetValue(body.EliteBodyId, out var knownBody))
                {
                    if (body.IsMainStar == false && knownBody.DistanceFromArrivalLs == 0)
                    {
                        knownBody.DistanceFromArrivalLs = body.DistanceToArrival;
                        bodiesupdated = true;
                    }
                    if (body.Type == "Star" && knownBody is SystemBody sbody && sbody.StarType == StarType.Unknown)
                    {
                        sbody.StarType = Spansh.SpanshHelpers.SpanshToStarType(body.SubType ?? string.Empty);
                        sbody.DistanceFromArrivalLs = body.DistanceToArrival;
                        sbody.EstimatedValue = body.EstimatedMappingValue;
                        sbody.EstimatedScanValue = body.EstimatedScanValue;
                        sbody.SetScanState(ScanState.SpanshSystemApi);
                        bodiesupdated = true;
                    }
                    if (body.Type == "Planet" && knownBody is SystemBody pbody && pbody.PlanetClass == PlanetClass.Unknown)
                    {
                        pbody.PlanetClass = Spansh.SpanshHelpers.SpanshToPlanetClass(body.SubType ?? string.Empty);
                        pbody.DistanceFromArrivalLs = body.DistanceToArrival;
                        pbody.EstimatedValue = body.EstimatedMappingValue;
                        pbody.EstimatedScanValue = body.EstimatedScanValue;
                        pbody.SetScanState(ScanState.SpanshSystemApi);
                        KnownToApi = true;
                        bodiesupdated = true;
                    }
                    if (!knownBody.KnownToApi)
                    {
                        knownBody.KnownToApi = true;
                        bodiesupdated = true;
                    }
                    continue;
                }

                Bodies.TryAdd(body.EliteBodyId, new SystemBody(body, this));
                bodiesupdated = true;
            }
            return (systemUpdated, bodiesupdated);
        }

        internal void MarkBodiesSold()
        {
            foreach (var body in Bodies)
            {
                if (body.Value.ScanState < ScanState.Fss)
                    continue;
                body.Value.BodyDataState = body.Value.ScanState == ScanState.Fss ? DataState.SoldFSS : DataState.SoldDSS;
            }
        }

        internal void MarkBodiesLost()
        {
            foreach (var body in Bodies)
            {
                if (body.Value.BodyDataState >= DataState.SoldFSS)
                    continue;
                body.Value.BodyDataState = DataState.Lost;
                body.Value.ScanState = ScanState.None;
            }
        }

        internal void MarkExoLost()
        {
            foreach (var body in Bodies)
            {
                body.Value.MarkExoLost();
            }
        }

        public static bool operator !=(StarSystem? obj1, StarSystem? obj2) => !(obj1 == obj2);

        public int CompareTo(object? obj)
        {
            if (obj is not null && obj is StarSystem other && other.Name is not null && Name is not null)
            {
                return string.Compare(Name, other.Name, StringComparison.OrdinalIgnoreCase);
            }

            return 1;
        }

        public override bool Equals(object? obj)
        {
            return CompareTo(obj) == 0;
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Name?.GetHashCode(), Position.GetHashCode());
        }

        internal ulong GetCommanderCartoValue(DateTime dateTime)
        {
            return Bodies.Values.Sum(x => x.GetCommanderSaleValue(dateTime));
        }

        internal bool HasBodyScansAfterDate(DateTime ignoredCartoDate)
        {
            return Bodies.Values.Any(x => x.ScanDate >= ignoredCartoDate);
        }

        internal long GetCommanderExoValue(DateTime dateTime)
        {
            return Bodies.Values.Sum(x => x.GetCommanderExoValue(dateTime));
        }

        internal long GetCommanderExoBonus(DateTime dateTime)
        {
            return Bodies.Values.Sum(x => x.GetCommanderExoBonus(dateTime));
        }

        internal bool HasUnsold => Bodies.Values.Any(x => !x.NonBody && x.BodyDataState == DataState.Unsold);
        internal bool HasLost => Bodies.Values.Any(x => !x.NonBody && x.BodyDataState == DataState.Lost);
        internal bool HasSold => Bodies.Values.Any(x => !x.NonBody && x.BodyDataState >= DataState.SoldFSS);

        public static bool operator ==(StarSystem? obj1, StarSystem? obj2)
        {
            if (ReferenceEquals(obj1, obj2))
                return true;
            if (obj1 is null)
                return false;
            if (obj2 is null)
                return false;
            return obj1.Name.Equals(obj2.Name);
        }
    }
}