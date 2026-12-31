using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Helpers;
using ODEliteTracker.Models.CustomClasses;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Spansh;
using ODExobiology;

namespace ODEliteTracker.Models.Galaxy
{
    public enum ScanState
    {
        None,
        SpanshSystemApi,
        SpanshDumpApi,
        FssBodySignals,
        SAASignals,
        SAAScanComplete,
        Fss,
        Dss,
    }

    public sealed class SystemBody : SystemBodyBase
    {
        //Spansh unit conversions
        private const double MetresPerAu = 149_597_870_700;
        private const double SolarRadiusKm = 695_500;
        private const double PascalsPerAtmosphere = 101_325;

        /// <summary>Rather than Spansh, when the user hasn't scanned it.</summary>
        public bool IsFromEdsm { get; }
        /// <summary>From a scan that isn't in use, as it is older than Log Age or another commander's. Treated as a website's would be.</summary>
        public bool IsSavedScan => SavedBy is not null;
        /// <summary>The commander a saved scan is from. Empty if they have been removed since, and null if it isn't one.</summary>
        public string? SavedBy { get; }
        /// <summary>False if there could be signals on it that nothing in the journals mentions.</summary>
        public bool AreSignalsKnown { get; private set; } = true;
        public double AbsoluteMagnitude { get; private set; }
        public double Age_MY { get; private set; }
        public AtmosphereDescription Atmosphere { get; private set; }
        public List<ScanItemComponent>? AtmosphereComposition { get; private set; }
        public AtmosphereClass AtmosphereType { get; private set; }
        public double AxialTilt { get; private set; }
        public Composition Composition { get; set; }
        public bool Landable { get; set; }
        public double MassEM { get; private set; }
        public List<ShipMaterials>? Materials { get; private set; }
        public List<BodyParent>? Parents { get; private set; }
        public PlanetClass PlanetClass { get; set; }
        public double Radius { get; private set; }
        public List<PlanetRing>? Rings { get; private set; }
        public double RotationPeriod { get; private set; }
        public StarLuminosity StarLuminosity { get; private set; }
        public StarType StarType { get; set; }
        public double StellarMass { get; private set; }
        public double SurfaceGravity { get; private set; }
        public double SurfacePressure { get; private set; }
        /// <summary>
        /// Volcanic moons like Io. The journal gives the gas but no description, and the game doesn't count it as an atmosphere.
        /// These have 4 pascals at most, where the thinnest real ones have 100.
        /// </summary>
        public bool HasTraceAtmosphere => AtmosphereType == AtmosphereClass.SulphurDioxide && SurfacePressure < 50;
        public double SurfaceTemp { get; private set; }
        public TerraformState TerraformState { get; private set; }
        public bool TidalLock { get; private set; }
        /// <summary>Only given for bodies with rings and stars with belts, but it is the same for the whole system.</summary>
        public ReserveLevel Reserves { get; private set; }
        public bool WasMapped { get; private set; }
        public bool WasDiscovered { get; private set; }
        public bool WasFootfalled { get; private set; }
        public Volcanism Volcanism { get; private set; }
        //FSS/DSS
        public bool EfficientMapped { get; set; }
        public int GeoSignalCount { get; private set; }
        public int BioSignalCount { get; private set; }
        public int PlanetaryMiningSignalCount { get; private set; }

        public StarType GoverningStar = StarType.Unknown;

        public bool IsStar => StarType != StarType.Unknown;
        public bool IsPlanet => PlanetClass != PlanetClass.Unknown;
        public bool Terraformable { get { return TerraformState is TerraformState.Terraformable or TerraformState.Terraforming or TerraformState.Terraformed; } }
        public uint FssValue { get; private set; }
        public uint MappedValueMin { get; private set; }
        public uint MappedValue { get; private set; }
        public ulong EstimatedValue { get; set; }
        public ulong EstimatedScanValue { get; set; }
        public int ScannedExoCount => OrganicScanItems?.Count(x => x.ScanStage == OrganicScanStage.Analyse || (x.ScanStage == OrganicScanStage.DSS && x.DataState == DataState.Lost)) ?? 0;
        public long MinExoValue { get; set; }
        public long MaxExoValue { get; set; }
        public bool NonBody => PlanetClass == PlanetClass.Unknown && StarType == StarType.Unknown;
        public bool CheckedForPredictions { get; internal set; }
        public bool HasScannedExo => OrganicScanItems?.Any(x => x.ScanStage == OrganicScanStage.Analyse || (x.ScanStage == OrganicScanStage.DSS && x.DataState == DataState.Lost)) == true;
        public bool HasUnsoldExo(DateTime dateTime) => OrganicScanItems?.Any(x => x.ScanTime >= dateTime && x.ScanStage == OrganicScanStage.Analyse && x.DataState == DataState.Unsold) == true;
        public bool HasSoldExo => OrganicScanItems?.Any(x => x.DataState >= DataState.SoldFSS) == true;
        public bool HasLostExo => OrganicScanItems?.Any(x => x.DataState == DataState.Lost) == true;
        public SnapshotList<OrganicScanItem>? OrganicScanItems { get; internal set; }

        public SystemBody(ScanEvent.ScanEventArgs e, StarSystem owner, bool odyssey) : base(owner, e)
        {
            UpdateFromScan(e, odyssey);
            ScanDate = e.Timestamp;
        }

        /// <summary>For showing what an old scan, or another commander's, says about a body, without it counting as this commander's.</summary>
        public SystemBody(ScanEvent.ScanEventArgs e, StarSystem owner, string commander) : base(owner, e)
        {
            UpdateFromScan(e, true);
            SavedBy = commander;
            ScanState = ScanState.SpanshDumpApi;
        }

        /// <summary>For a saved scan, as signals aren't part of one.</summary>
        /// <param name="found">Oldest first.</param>
        /// <param name="wasFssScanned">The FSS says what is there, but a body scanned by flying past it has nothing about its signals.</param>
        internal void SetSavedSignals(IReadOnlyCollection<JournalEventArgs> found, bool wasFssScanned, SpanshBody? website)
        {
            AreSignalsKnown = !Landable || wasFssScanned || found.Count > 0;
            if (website is not null)
                SetSignals(website);

            foreach (var signals in found)
            {
                var counts = signals switch
                {
                    FSSBodySignalsEvent.FSSBodySignalsEventArgs fss => fss.Signals.Select(x => (x.Type, x.Count)),
                    SAASignalsFoundEvent.SAASignalsFoundEventArgs mapped => mapped.Signals.Select(x => (x.Type, x.Count)),
                    _ => [],
                };
                foreach (var (type, count) in counts)
                {
                    if (type == "$SAA_SignalType_Biological;")
                        BioSignalCount = count;
                    else if (type == "$SAA_SignalType_Geological;")
                        GeoSignalCount = count;
                }
            }
        }

        public SystemBody(LocationEvent.LocationEventArgs args, StarSystem starSystem) : base(starSystem, args)
        {
        }

        public SystemBody(ScanBaryCentreEvent.ScanBaryCentreEventArgs args, StarSystem starSystem) : base(args, starSystem)
        {
        }
        //Spansh API DUMP
        public SystemBody(SpanshBody e, StarSystem starSystem) : base(starSystem, e)
        {
            AbsoluteMagnitude = e.AbsoluteMagnitude ?? 0;
            Age_MY = e.Age ?? 0;
            AscendingNode = e.AscendingNode;
            Atmosphere = SpanshHelpers.SpanshToAmosphereDesc(e.AtmosphereType ?? string.Empty);
            AtmosphereComposition = e.AtmosphereComposition is null ? null : [.. e.AtmosphereComposition.Select(x => new ScanItemComponent() { Name = x.Key.ToLower(), Percent = x.Value })];
            AtmosphereType = SpanshHelpers.SpanshToAmosphereClass(e.AtmosphereType ?? string.Empty);
            AxialTilt = e.AxialTilt ?? 0;
            DistanceFromArrivalLs = e.DistanceToArrival ?? 0;
            Eccentricity = e.OrbitalEccentricity;
            Landable = e.IsLandable;
            MassEM = e.EarthMasses ?? 0;
            MeanAnomaly = e.MeanAnomaly;
            OrbitDate = e.Timestamps?.MeanAnomaly.UtcDateTime ?? DateTime.MinValue;
            //TODO
            Materials = ParseSpanshMaterials(e.Materials);
            OrbitalInclination = e.OrbitalInclination;
            //Spansh gives periods in days already
            OrbitalPeriod = e.OrbitalPeriod;
            Parents = e.Parents is not null ? [.. e.Parents] : null;
            Periapsis = e.ArgOfPeriapsis;
            PlanetClass = SpanshHelpers.SpanshToPlanetClass(e.SubType ?? string.Empty);
            //Planets are in km already, stars are in solar radii
            Radius = e.Radius ?? (e.SolarRadius * SolarRadiusKm) ?? 0;
            //The journal lists a star's belts with its rings
            Rings = e.Rings is null && e.Belts is null ? null : [.. (e.Rings ?? []).Concat(e.Belts ?? []).Select(x => new PlanetRing()
            {
                Name = x.Name,
                RingClass = SpanshHelpers.SpanshToRingClass(x.Type),
                MassMT = x.Mass,
                InnerRad = x.InnerRadius,
                OuterRad = x.OuterRadius,
            })];
            RotationPeriod = e.RotationalPeriod ?? 0;
            ScanType = ScanType.Unknown;
            //au to metres
            SemiMajorAxis = e.SemiMajorAxis * MetresPerAu;
            if (!string.IsNullOrEmpty(e.Luminosity) && Enum.TryParse<StarLuminosity>(e.Luminosity, out var result))
            {
                StarLuminosity = result;
            }
            StarType = SpanshHelpers.SpanshToStarType(e.SubType ?? string.Empty);
            SurfaceGravity = e.Gravity ?? 0;
            //atmospheres to pascals
            SurfacePressure = e.SurfacePressure * PascalsPerAtmosphere ?? 0;
            SurfaceTemp = e.SurfaceTemperature ?? 0;
            StellarMass = e.SolarMasses ?? 0;

            TerraformState = SpanshHelpers.SpanshToTerraformState(e.TerraformingState);
            TidalLock = e.RotationalPeriodTidallyLocked ?? false;
            Reserves = Enum.TryParse<ReserveLevel>(e.ReserveLevel, true, out var reserves) ? reserves : ReserveLevel.Unknown;
            Volcanism = SpanshHelpers.SpanshToVolcanism(e.VolcanismType);
            SetSignals(e);
            //TODO
            //WasFootfalled =;
            //WasMapped =;
            IsFromEdsm = e.IsFromEdsm;
            SetScanState(ScanState.SpanshDumpApi);
        }

        private void SetSignals(SpanshBody body)
        {
            BioSignalCount = (int)(body.Signals?.Signals?.GetValueOrDefault("$SAA_SignalType_Biological;") ?? 0);
            GeoSignalCount = (int)(body.Signals?.Signals?.GetValueOrDefault("$SAA_SignalType_Geological;") ?? 0);
        }

        public SystemBody(SpanshApiBody body, StarSystem starSystem) : base(starSystem, body)
        {
            DistanceFromArrivalLs = body.DistanceToArrival;
            if (body.Type == "Star")
                StarType = SpanshHelpers.SpanshToStarType(body.SubType ?? string.Empty);
            if (body.Type == "Planet")
                PlanetClass = SpanshHelpers.SpanshToPlanetClass(body.SubType ?? string.Empty);
            EstimatedValue = body.EstimatedMappingValue;
            EstimatedScanValue = body.EstimatedScanValue;
            SetScanState(ScanState.SpanshSystemApi);
            KnownToApi = true;
        }

        public SystemBody(FSSBodySignalsEvent.FSSBodySignalsEventArgs fssBodySignals, StarSystem starSystem) : base(fssBodySignals, starSystem)
        {
            ScanState = ScanState.FssBodySignals;
            UpdateSignals(fssBodySignals);
        }

        public SystemBody(SAAScanCompleteEvent.SAAScanCompleteEventArgs saaScan, StarSystem starSystem) : base(saaScan, starSystem)
        {
            ScanState = ScanState.SAAScanComplete;
            EfficientMapped = saaScan.ProbesUsed <= saaScan.EfficiencyTarget;
        }

        public SystemBody(SAASignalsFoundEvent.SAASignalsFoundEventArgs saaSignals, StarSystem starSystem) : base(saaSignals, starSystem)
        {
            ScanState = ScanState.SAASignals;
            UpdateSignals(saaSignals, false);
        }

        private static List<ShipMaterials>? ParseSpanshMaterials(Dictionary<string, double>? materials)
        {
            if (materials == null)
                return null;

            var ret = new List<ShipMaterials>();
            foreach (var material in materials)
            {
                if (Enum.TryParse(material.Key.ToLower(), out PlanetMaterial mat))
                {
                    ret.Add(new ShipMaterials() { Name = mat, Percent = material.Value });
                }
            }
            ;

            return ret;
        }

        public void UpdateFromScan(ScanEvent.ScanEventArgs e, bool odyssey)
        {
            //TODO Check mapped by user
            AbsoluteMagnitude = e.AbsoluteMagnitude;
            Age_MY = e.Age_MY ?? 0;
            AscendingNode = e.AscendingNode;
            Atmosphere = e.Atmosphere;
            AtmosphereComposition = e.AtmosphereComposition is null ? null : new(e.AtmosphereComposition);
            AtmosphereType = e.PlanetClass == PlanetClass.EarthlikeBody ? AtmosphereClass.EarthLike : e.AtmosphereType;
            AxialTilt = e.AxialTilt;
            BodyId = e.BodyID;
            BodyName = e.BodyName;
            Composition = e.Composition;
            DistanceFromArrivalLs = e.DistanceFromArrivalLs;
            Eccentricity = e.Eccentricity;
            Landable = e.Landable;
            MassEM = e.MassEM ?? 0;
            MeanAnomaly = e.MeanAnomaly;
            OrbitDate = e.Timestamp;
            Materials = e.Materials is null ? null : new(e.Materials);
            OrbitalInclination = e.OrbitalInclination;
            //Convert period in seconds to days
            OrbitalPeriod = e.OrbitalPeriod != 0 ? e.OrbitalPeriod / 86400 : 0;
            Parents = e.Parents is not null ? [.. e.Parents] : null;
            Periapsis = e.Periapsis;
            PlanetClass = e.PlanetClass;
            Radius = e.Radius != 0 ? e.Radius / 1000 : 0;
            Rings = e.Rings is null ? null : new(e.Rings);
            RotationPeriod = e.RotationPeriod / 86400 ?? 0;
            ScanType = e.ScanType;
            SemiMajorAxis = e.SemiMajorAxis;
            StarLuminosity = e.Luminosity;
            StarType = e.StarType;
            StellarMass = e.StellarMass ?? 0;
            SurfaceGravity = e.SurfaceGravity / 9.81 ?? 0;
            SurfacePressure = e.SurfacePressure ?? 0;
            SurfaceTemp = e.SurfaceTemperature ?? 0;
            TerraformState = e.TerraformState;
            TidalLock = e.TidalLock;
            Reserves = e.ReserveLevel;
            Volcanism = e.Volcanism;
            WasFootfalled = e.WasFootfalled;
            //Once a scan has said it was mapped it stays mapped. The scan straight after the commander maps it says false
            WasMapped |= e.WasMapped;
            //Account for bubble bodies which show as mapped but not discovered
            WasDiscovered = WasMapped || e.WasDiscovered;
            switch (ScanState)
            {
                case ScanState.None:
                case ScanState.SpanshSystemApi:
                case ScanState.SpanshDumpApi:
                case ScanState.FssBodySignals:
                    ScanState = ScanState.Fss;
                    break;
                case ScanState.SAASignals:
                case ScanState.SAAScanComplete:
                    ScanState = ScanState.Dss;
                    break;
                case ScanState.Fss:
                case ScanState.Dss:
                    break;
            }
            SetUnSold();
            ScanDate = e.Timestamp;
            CalcValues(odyssey);
        }

        internal void SetUnSold()
        {
            //If somethings was marked as lost and then scanned again
            //Change the state to unsold
            if (BodyDataState < DataState.SoldFSS)
                BodyDataState = DataState.Unsold;
        }
        public void SetScanState(ScanState state)
        {
            if (state <= ScanState)
                return;
            ScanState = state;
        }

        public void UpdateSignals(SAASignalsFoundEvent.SAASignalsFoundEventArgs e, bool setScanState = true)
        {
            foreach (SAASignal signal in e.Signals)
            {
                switch (signal.Type)
                {
                    case "$SAA_SignalType_Biological;":
                        BioSignalCount = signal.Count;
                        break;
                    case "$SAA_SignalType_Geological;":
                        GeoSignalCount = signal.Count;
                        break;
                    case "$PlanetaryMiningLocation_Name;":
                        PlanetaryMiningSignalCount = signal.Count;
                        break;
                    default:
                        break;
                }
            }


            if (BioSignalCount > 0 && e.Genuses != null)
            {
                OrganicScanItems ??= [];

                foreach (var genus in e.Genuses)
                {
                    var known = OrganicScanItems.Where(x => x.GenusCodex == genus.Genus);

                    if (known.Count() > 1)
                    {
                        foreach (var scan in known)
                        {
                            if (scan.ScanStage > OrganicScanStage.Prediction)
                                continue;

                            scan.ScanStage = OrganicScanStage.MultiChoice;
                        }
                        continue;
                    }
                    if (known != null && known.Count() == 1)
                    {
                        var scan = known.First();

                        if (scan.ScanStage > OrganicScanStage.DSS)
                            continue;
                        scan.GenusLocalised = genus.Genus_Localised;
                        scan.ScanStage = OrganicScanStage.DSS;
                        scan.IsDssConfirmed = true;
                        continue;
                    }
                    //If we get this far then nothing was found
                    var notPredicted = OrganicScanItems.FirstOrDefault(x => x.GenusLocalised == "Not Predicted");

                    if (notPredicted != null)
                    {
                        notPredicted.UpdateFromDss(genus, e.Timestamp);
                        continue;
                    }

                    var scanItem = new OrganicScanItem(genus, this, e.Timestamp)
                    {
                        Info = OrganicValues.GetOrganicInfo(genus.Genus, genus.Genus_Localised, e.Timestamp)
                    };

                    OrganicScanItems.Add(scanItem);
                }

                //Every genus is known now, so there is nothing left for these to stand for
                if (e.Genuses.Count > 0)
                    OrganicScanItems.RemoveAll(x => x.GenusCodex == OrganicScanItem.NotPredictedCodex && x.ScanStage == OrganicScanStage.Prediction);
            }
            if (!setScanState)
                return;
            SetScanState(ScanState.Dss);
            SetUnSold();
        }

        internal ulong GetCommanderValue(DateTime dateTime)
        {
            if (ScanDate < dateTime)
                return 0;
            if (ScanState < ScanState.Fss || BodyDataState == DataState.Lost)
                return 0;

            if (ScanState == ScanState.Fss && BodyDataState == DataState.Unsold)
                return FssValue;

            if (ScanState == ScanState.Dss && BodyDataState < DataState.SoldDSS)
            {
                return BodyDataState == DataState.SoldFSS ? MappedValue - FssValue : MappedValue;
            }
            return 0;
        }

        /// <summary>What selling this is likely to pay at a station, for totals. <see cref="GetCommanderValue"/> is the most it can be.</summary>
        internal ulong GetCommanderSaleValue(DateTime dateTime)
        {
            if (GetCommanderValue(dateTime) == 0)
                return 0;
            if (ScanState != ScanState.Dss)
                return GetSaleValue(false, true);
            if (BodyDataState != DataState.SoldFSS)
                return GetSaleValue(true, true);

            var mapped = GetSaleValue(true, false);
            var scanned = GetSaleValue(false, false);
            return mapped > scanned ? mapped - scanned : 0;
        }

        /// <summary>What there is to earn from this in all: scanned, mapped efficiently and not sold yet. Someone else has been there if it is only known from a website.</summary>
        internal ulong GetPossibleSaleValue()
        {
            if (BodyDataState == DataState.SoldDSS)
                return 0;
            if (ScanState < ScanState.Fss)
                return MathsHelpers.GetSaleValue(DateTime.UtcNow, StarType, PlanetClass, StellarMass, MassEM, true, true, Terraformable, true, IsPlanet, IsPlanet, true);

            var efficient = IsPlanet && (ScanState != ScanState.Dss || EfficientMapped);
            var isSold = BodyDataState == DataState.SoldFSS;
            var value = MathsHelpers.GetSaleValue(ScanDate, StarType, PlanetClass, StellarMass, MassEM, WasDiscovered, WasMapped, Terraformable, isOdyssey, IsPlanet, efficient, !isSold);
            if (!isSold)
                return value;

            var sold = GetSaleValue(false, false);
            return value > sold ? value - sold : 0;
        }

        private uint GetSaleValue(bool mapped, bool withHonkBonus)
            => MathsHelpers.GetSaleValue(ScanDate, StarType, PlanetClass, StellarMass, MassEM, WasDiscovered, WasMapped, Terraformable, isOdyssey, mapped, mapped && EfficientMapped, withHonkBonus);

        internal long GetCommanderExoValue(DateTime dateTime)
        {
            return GetUnsoldExo(dateTime)?.Sum(x => x.TotalValue) ?? 0;
        }

        /// <summary>The part of <see cref="GetCommanderExoValue"/> that is the first logged bonus</summary>
        internal long GetCommanderExoBonus(DateTime dateTime)
        {
            return GetUnsoldExo(dateTime)?.Sum(x => (long)x.Bonus) ?? 0;
        }

        private IEnumerable<OrganicScanItem>? GetUnsoldExo(DateTime dateTime)
            => OrganicScanItems?.Where(x => x.ScanTime >= dateTime
                                        && x.DataState == DataState.Unsold
                                        && x.ScanStage == OrganicScanStage.Analyse);

        internal void UpdateSignals(FSSBodySignalsEvent.FSSBodySignalsEventArgs e)
        {
            foreach (FSSSignal signal in e.Signals)
            {
                switch (signal.Type)
                {
                    case "$SAA_SignalType_Biological;":
                        BioSignalCount = signal.Count;
                        break;
                    case "$SAA_SignalType_Geological;":
                        GeoSignalCount = signal.Count;
                        break;
                    case "$PlanetaryMiningLocation_Name;":
                        PlanetaryMiningSignalCount = signal.Count;
                        break;
                    default:
                        break;
                }
            }
        }

        private bool isOdyssey;

        public void CalcValues(bool odyssey)
        {
            isOdyssey = odyssey;
            if (IsStar)
            {
                FssValue = MappedValue = MathsHelpers.GetBodyValue(ScanDate, StarType, PlanetClass.Unknown, StellarMass, null, false, false, false, false, false, false);
                return;
            }
            if (IsPlanet)
            {
                FssValue = MathsHelpers.GetBodyValue(ScanDate, StarType.Unknown, PlanetClass, StellarMass, MassEM, WasDiscovered, WasMapped, Terraformable, odyssey, false, false);

                MappedValueMin = MathsHelpers.GetBodyValue(ScanDate, StarType.Unknown, PlanetClass, StellarMass, MassEM, WasDiscovered, WasMapped, false, odyssey, true, true);
                MappedValue = MathsHelpers.GetBodyValue(ScanDate, StarType.Unknown, PlanetClass, StellarMass, MassEM, WasDiscovered, WasMapped, Terraformable, odyssey, true, true);
                return;
            }
            //Non body (Asteroid Belt or such)
            FssValue = MappedValue = MappedValueMin = 0;
        }

        internal void MarkExoLost()
        {
            if (OrganicScanItems is null || OrganicScanItems.Count == 0)
                return;

            foreach (var item in OrganicScanItems)
            {
                if (item.ScanStage == OrganicScanStage.Analyse && item.DataState == DataState.Unsold)
                {
                    foreach (var location in item.ScanLocations)
                    {
                        //Keep the scan location so they can still be found on the map if need be
                        location.ScanStage = OrganicScanStage.Codex;
                    }
                    item.ScanStage = OrganicScanStage.DSS;
                    item.DataState = DataState.Lost;
                }
            }
        }
    }
}