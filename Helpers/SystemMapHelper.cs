using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.Colonisation.Planner;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Spansh;
using ODMVVM.Colonisation;
using ODMVVM.SystemMap;

namespace ODEliteTracker.Helpers
{
    /// <summary>Turns the tracker's bodies into those the system map uses.</summary>
    public static class SystemMapHelper
    {
        private const double SolarMassInEarths = 332_946;

        /// <summary>The user's own scans, with anything they haven't scanned filled in from Spansh.</summary>
        /// <param name="savedScans">Oldest first. These fill in for the commander's own, and come before what the websites have.</param>
        public static List<SystemBody> MergeBodies(StarSystem system, SpanshSystem? spansh, IReadOnlyList<SavedScan>? savedScans = null)
        {
            var bodies = GetKnownBodies(system).Where(HasDetails).ToDictionary(x => x.BodyId);

            foreach (var body in GetSavedBodies(system, spansh, savedScans ?? []))
                bodies.TryAdd(body.BodyId, body);

            foreach (var body in spansh?.Bodies ?? [])
            {
                if (!bodies.ContainsKey(body.BodyId))
                    bodies.Add(body.BodyId, new(body, system));
            }

            return [.. bodies.Values.OrderBy(x => x.BodyId)];
        }

        /// <summary>From before this the FSS didn't say in the journal what signals a body has.</summary>
        private static readonly DateTime firstBodySignals = new(2022, 10, 1, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>The newest scan of each body, but one with its whole orbit is worth more than one without.</summary>
        private static List<SystemBody> GetSavedBodies(StarSystem system, SpanshSystem? spansh, IReadOnlyList<SavedScan> saved)
        {
            var websites = spansh?.Bodies.DistinctBy(x => x.BodyId).ToDictionary(x => x.BodyId) ?? [];
            var signals = saved.Select(x => x.Scan)
                               .Where(x => x is FSSBodySignalsEvent.FSSBodySignalsEventArgs { Signals: not null } or SAASignalsFoundEvent.SAASignalsFoundEventArgs { Signals: not null })
                               .ToLookup(x => x is FSSBodySignalsEvent.FSSBodySignalsEventArgs fss ? fss.BodyID : ((SAASignalsFoundEvent.SAASignalsFoundEventArgs)x).BodyID);
            var fssScanned = saved.Select(x => x.Scan)
                                  .OfType<ScanEvent.ScanEventArgs>()
                                  .Where(x => x.ScanType == ScanType.Detailed && x.Timestamp >= firstBodySignals)
                                  .Select(x => x.BodyID)
                                  .ToHashSet();

            var ret = saved.Select(x => x.Scan switch
                           {
                               ScanEvent.ScanEventArgs scan => new SystemBody(scan, system, x.Commander),
                               ScanBaryCentreEvent.ScanBaryCentreEventArgs barycentre => new SystemBody(barycentre, system),
                               _ => null,
                           })
                           .OfType<SystemBody>()
                           .Where(x => x.IsBarycentre || x.Radius > 0)
                           .GroupBy(x => x.BodyId)
                           .Select(x => x.LastOrDefault(y => y.HasOrbitPosition) ?? x.Last())
                           .ToList();

            foreach (var body in ret.Where(x => x.IsSavedScan))
                body.SetSavedSignals([.. signals[body.BodyId]], fssScanned.Contains(body.BodyId), websites.GetValueOrDefault(body.BodyId));
            return ret;
        }

        /// <summary>How many bodies there are, leaving out belts and barycentres. Zero if the system was never honked.</summary>
        public static int GetSavedBodyCount(IReadOnlyList<SavedScan>? saved)
        {
            return saved?.Select(x => x.Scan switch
            {
                FSSAllBodiesFoundEvent.FSSAllBodiesFoundEventArgs all => all.Count,
                FSSDiscoveryScanEvent.FSSDiscoveryScanEventArgs honk => honk.BodyCount,
                _ => 0,
            }).DefaultIfEmpty(0).Max() ?? 0;
        }

        /// <summary>
        /// Body and star counts for a system worked out from its saved scans (every commander, full
        /// history). Bodies come from the honk and stars from the individual star scans; AllFound is
        /// true once an FSSAllBodiesFound was saved. Bodies is zero when the system was never honked,
        /// and Stars is zero when no star there was ever scanned.
        /// </summary>
        public static (int Bodies, int Stars, bool AllFound) GetSavedCounts(ulong address, string name, IReadOnlyList<SavedScan>? saved)
        {
            var allFound = saved?.Any(x => x.Scan is FSSAllBodiesFoundEvent.FSSAllBodiesFoundEventArgs) == true;
            var stars = 0;
            if (CreateSavedSystem(address, name, saved) is { } system)
                stars = MergeBodies(system, null, saved).Count(x => x.IsStar);
            return (GetSavedBodyCount(saved), stars, allFound);
        }

        /// <summary>Null if nothing was scanned there.</summary>
        public static StarSystem? CreateSavedSystem(ulong address, string name, IReadOnlyList<SavedScan>? saved)
        {
            if (saved?.Any(x => x.Scan is ScanEvent.ScanEventArgs) != true)
                return null;

            return saved[^1].Scan switch
            {
                FSDJumpEvent.FSDJumpEventArgs jump => new(jump),
                LocationEvent.LocationEventArgs location => new(location),
                CarrierJumpEvent.CarrierJumpEventArgs carrier => new(carrier),
                _ => new(address, name),
            };
        }

        /// <summary>Scans are added by the thread reading the journal, which can be in the middle of this.</summary>
        private static List<SystemBody> GetKnownBodies(StarSystem system)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    var ret = new List<SystemBody>();
                    foreach (var body in system.Bodies.Values)
                        ret.Add(body);
                    return ret;
                }
                catch (InvalidOperationException) when (attempt < 100)
                {
                    Thread.Sleep(1);
                }
            }
        }

        /// <summary>A body can be known from only its signals or a value from Spansh, which isn't enough to place it.</summary>
        private static bool HasDetails(SystemBody body)
        {
            return body.ScanState >= ScanState.Fss && body.Radius > 0 || body.IsBarycentre;
        }

        /// <summary>
        /// False if something can't be placed at a point in time. Barycentres are easily missed when scanning,
        /// and older journals don't say where along its orbit a body was.
        /// </summary>
        public static bool HasAllOrbits(IReadOnlyCollection<SystemBody> bodies)
        {
            var known = bodies.Where(x => x.HasOrbitPosition).Select(x => x.BodyId).ToHashSet();
            // The last parent is what the whole system orbits, which doesn't move
            return bodies.All(x => x.Parents is not { Count: > 0 } parents
                                   || known.Contains(x.BodyId) && parents.Take(parents.Count - 1).All(y => known.Contains(y.BodyID)));
        }

        /// <param name="spansh">For the orbits of any bodies scanned before the journal had all of it.</param>
        /// <param name="plan">For the builds, and the numbers of slots the user has put in.</param>
        public static List<MapBody> ToMapBodies(IEnumerable<SystemBody> bodies, SpanshSystem? spansh = null, ColonyPlan? plan = null)
        {
            var ret = new List<MapBody>();

            foreach (var body in bodies)
            {
                var isClosed = ClosedSystems.Contains(body.Owner.Address);
                if (GetBodyType(body) is not { } type)
                    continue;

                var orbit = body;
                if (!body.HasOrbitPosition && spansh?.Bodies.FirstOrDefault(x => x.BodyId == body.BodyId) is { } spanshBody)
                    orbit = new(spanshBody, body.Owner);

                ret.Add(new()
                {
                    Id = body.BodyId,
                    Name = type == MapBodyType.Barycentre ? string.Empty : body.BodyNameLocal,
                    Type = type,
                    StarClass = body.IsStar ? body.StarType.ToString() : string.Empty,
                    Parents = GetParents(body),
                    RadiusKm = body.Radius,
                    Mass = body.IsStar ? body.StellarMass * SolarMassInEarths : body.MassEM,
                    SemiMajorAxis = body.SemiMajorAxis,
                    OrbitalPeriodDays = body.OrbitalPeriod,
                    Eccentricity = orbit.Eccentricity,
                    OrbitalInclination = orbit.OrbitalInclination,
                    Periapsis = orbit.Periapsis,
                    AscendingNode = orbit.AscendingNode,
                    MeanAnomaly = orbit.MeanAnomaly,
                    OrbitEpoch = orbit.HasOrbitPosition ? orbit.OrbitDate : DateTime.MinValue,
                    AxialTilt = body.AxialTilt,
                    DistanceFromArrivalLs = body.DistanceFromArrivalLs,
                    SurfaceTemperature = body.SurfaceTemp,
                    Gravity = body.SurfaceGravity,
                    Landable = body.Landable,
                    // Spansh leaves this blank for Earth-likes
                    HasAtmosphere = type == MapBodyType.EarthLike || !body.HasTraceAtmosphere && body.AtmosphereType is not AtmosphereClass.None and not AtmosphereClass.NoAtmosphere and not AtmosphereClass.Unknown,
                    Terraformable = body.Terraformable,
                    IsGeological = body.Volcanism != Volcanism.None || body.GeoSignalCount > 0,
                    IsBiological = body.BioSignalCount > 0,
                    TidallyLocked = body.TidalLock,
                    OrbitalSlots = isClosed ? null : GetSlots(plan?.OrbitalSlots, body.BodyId),
                    KnownSurfaceSlots = isClosed ? 0 : GetSlots(plan?.SurfaceSlots, body.BodyId),
                    OrbitalBuilds = GetOrbitalBuilds(plan, body.BodyId),
                    SurfaceBuildCount = CountSurfaceBuilds(plan, body.BodyId),
                    Rings = GetRings(body),
                });

                ret.AddRange(GetBelts(body, plan));
            }

            return ret;
        }

        /// <summary>Null when nothing in the system has said.</summary>
        public static ColonyReserves? GetReserves(IEnumerable<SystemBody> bodies)
        {
            return bodies.Select(x => x.Reserves).FirstOrDefault(x => x != ReserveLevel.Unknown) switch
            {
                ReserveLevel.Unknown => null,
                ReserveLevel.Common => ColonyReserves.Common,
                ReserveLevel.Low or ReserveLevel.Depleted => ColonyReserves.Low,
                _ => ColonyReserves.High,
            };
        }

        public static IReadOnlyList<MapBuild> GetOrbitalBuilds(ColonyPlan? plan, int id)
        {
            if (plan is null)
                return [];

            return [.. plan.Builds.Where(x => x.BodyId == id)
                                  .Select(x => (Build: x, ColonyAssetCatalogue.Find(x.Build, x.Type)!.Asset))
                                  .Where(x => !x.Asset.IsSurface)
                                  .Select(x => new MapBuild(x.Build.Name.Length > 0 ? x.Build.Name : x.Asset.Name, x.Asset.Kind, x.Build.Status, x.Build == plan.Builds[0]) { Id = x.Build.Id })];
        }

        public static int? CountSurfaceBuilds(ColonyPlan? plan, int id)
        {
            return plan?.Builds.Count(x => x.BodyId == id && ColonyAssetCatalogue.Find(x.Build, x.Type)!.Asset.IsSurface);
        }

        private static int? GetSlots(Dictionary<int, int>? slots, int id) => slots?.TryGetValue(id, out var ret) == true ? ret : null;

        private static List<MapParent> GetParents(SystemBody body)
        {
            var ret = new List<MapParent>();
            foreach (var parent in body.Parents ?? [])
            {
                MapParentType? type = parent.Type switch
                {
                    ParentType.Null => MapParentType.Barycentre,
                    ParentType.Star => MapParentType.Star,
                    ParentType.Planet => MapParentType.Planet,
                    _ => null,
                };
                if (type is { } known)
                    ret.Add(new(parent.BodyID, known));
            }
            return ret;
        }

        /// <summary>Belts have no body of their own in the journal, only the clusters in them, so the star's list is used.</summary>
        private static IEnumerable<MapBody> GetBelts(SystemBody body, ColonyPlan? plan)
        {
            if (!body.IsStar || body.Rings is null)
                yield break;

            for (var i = 0; i < body.Rings.Count; i++)
            {
                var belt = body.Rings[i];
                if (!IsBelt(belt))
                    continue;

                yield return new()
                {
                    // Can't clash with a real body
                    Id = GetBeltId(body.BodyId, i),
                    Name = belt.Name.StartsWith(body.Owner.Name, StringComparison.OrdinalIgnoreCase) ? belt.Name[body.Owner.Name.Length..].Trim() : belt.Name,
                    Type = MapBodyType.Belt,
                    Parents = [new(body.BodyId, MapParentType.Star), .. GetParents(body)],
                    SemiMajorAxis = (belt.InnerRad + belt.OuterRad) / 2,
                    OrbitalSlots = ClosedSystems.Contains(body.Owner.Address) ? null : GetSlots(plan?.OrbitalSlots, GetBeltId(body.BodyId, i)),
                    OrbitalBuilds = GetOrbitalBuilds(plan, GetBeltId(body.BodyId, i)),
                };
            }
        }

        public static int GetBeltId(int starId, int index) => -((starId * 100) + index + 1);

        public static bool IsBelt(PlanetRing ring) => ring.Name.EndsWith("Belt", StringComparison.OrdinalIgnoreCase);

        private static List<MapRing> GetRings(SystemBody body)
        {
            if (body.Radius <= 0 || body.Rings is null)
                return [];

            var radius = body.Radius * 1000;
            return [.. body.Rings.Where(x => !IsBelt(x)).Select(x => new MapRing(x.InnerRad / radius, x.OuterRad / radius, x.RingClass switch
            {
                "eRingClass_Icy" => MapRingType.Icy,
                "eRingClass_Metalic" => MapRingType.Metallic,
                "eRingClass_MetalRich" => MapRingType.MetalRich,
                _ => MapRingType.Rocky,
            }))];
        }

        private static MapBodyType? GetBodyType(SystemBody body)
        {
            if (body.IsBarycentre)
                return MapBodyType.Barycentre;

            if (body.IsStar)
            {
                var name = body.StarType.ToString();
                return body.StarType switch
                {
                    StarType.N => MapBodyType.NeutronStar,
                    StarType.H or StarType.SupermassiveBlackHole => MapBodyType.BlackHole,
                    _ => name.StartsWith('D') ? MapBodyType.WhiteDwarf : MapBodyType.Star,
                };
            }

            return body.PlanetClass switch
            {
                PlanetClass.MetalRichBody => MapBodyType.MetalRich,
                PlanetClass.HighMetalContentBody => MapBodyType.HighMetalContent,
                PlanetClass.RockyBody => MapBodyType.Rocky,
                PlanetClass.RockyIceBody => MapBodyType.RockyIce,
                PlanetClass.IcyBody => MapBodyType.Icy,
                PlanetClass.EarthlikeBody => MapBodyType.EarthLike,
                PlanetClass.WaterWorld => MapBodyType.WaterWorld,
                PlanetClass.AmmoniaWorld => MapBodyType.AmmoniaWorld,
                PlanetClass.WaterGiant => MapBodyType.WaterGiant,
                PlanetClass.GasGiantWithWaterBasedLife => MapBodyType.GasGiantWaterLife,
                PlanetClass.GasGiantWithAmmoniaBasedLife => MapBodyType.GasGiantAmmoniaLife,
                PlanetClass.SudarskyClassIGasGiant => MapBodyType.GasGiantClass1,
                PlanetClass.SudarskyClassIIGasGiant => MapBodyType.GasGiantClass2,
                PlanetClass.SudarskyClassIIIGasGiant => MapBodyType.GasGiantClass3,
                PlanetClass.SudarskyClassIVGasGiant => MapBodyType.GasGiantClass4,
                PlanetClass.SudarskyClassVGasGiant => MapBodyType.GasGiantClass5,
                PlanetClass.HeliumGasGiant or PlanetClass.HeliumRichGasGiant => MapBodyType.HeliumGasGiant,
                // Clusters in a belt, which are drawn as the belt
                _ => null,
            };
        }
    }
}
