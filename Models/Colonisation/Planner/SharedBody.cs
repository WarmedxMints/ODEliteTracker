using Newtonsoft.Json;
using ODMVVM.SystemMap;
using System.ComponentModel;
using System.Globalization;

namespace ODEliteTracker.Models.Colonisation.Planner
{
    /// <summary>What the planner needs to know about a body, for those who have no other way to get it.</summary>
    public sealed class SharedBody
    {
        private const int MaxId = 100_000;
        private const int MaxNameLength = 40;
        internal const int MaxParents = 30;
        private const int MaxRings = 20;
        // Far more than anything in the game, so it can still be drawn
        private const double MaxNumber = 1e18;
        private const double MaxRing = 1e7;

        /// <summary>The game's BodyID. Belts don't have one, so theirs are from <see cref="Helpers.SystemMapHelper.GetBeltId"/>.</summary>
        [JsonProperty("id")] public int Id { get; set; }
        [JsonProperty("name"), DefaultValue("")] public string? Name { get; set; } = string.Empty;
        [JsonProperty("type")] public string? Type { get; set; }
        /// <summary>As the journal has it: "K", "TTS".</summary>
        [JsonProperty("star"), DefaultValue("")] public string? StarClass { get; set; } = string.Empty;
        /// <summary>Nearest first, such as "P5 B2 S0" for planet 5, barycentre 2 and star 0.</summary>
        [JsonProperty("parents"), DefaultValue("")] public string? Parents { get; set; } = string.Empty;
        /// <summary>In km.</summary>
        [JsonProperty("radius")] public double Radius { get; set; }
        /// <summary>In Earth masses.</summary>
        [JsonProperty("mass")] public double Mass { get; set; }
        /// <summary>The semi-major axis, in metres.</summary>
        [JsonProperty("orbit")] public double Orbit { get; set; }
        /// <summary>In days, to tell which bodies are a pair. Only for those that orbit a barycentre.</summary>
        [JsonProperty("period")] public double Period { get; set; }
        /// <summary>From where ships arrive, in light seconds. Only where an orbit isn't known.</summary>
        [JsonProperty("distance")] public double Distance { get; set; }
        /// <summary>In kelvin. This and the gravity are only there when they matter.</summary>
        [JsonProperty("temp")] public double Temperature { get; set; }
        /// <summary>In g.</summary>
        [JsonProperty("gravity")] public double Gravity { get; set; }
        [JsonProperty("landable")] public bool Landable { get; set; }
        [JsonProperty("atmosphere")] public bool HasAtmosphere { get; set; }
        [JsonProperty("terraformable")] public bool Terraformable { get; set; }
        [JsonProperty("geo")] public bool IsGeological { get; set; }
        [JsonProperty("bio")] public bool IsBiological { get; set; }
        [JsonProperty("locked")] public bool TidallyLocked { get; set; }
        [JsonProperty("rings")] public List<SharedRing?>? Rings { get; set; }

        public sealed class SharedRing
        {
            [JsonProperty("type")] public string? Type { get; set; }
            /// <summary>Both are in planet radii.</summary>
            [JsonProperty("inner")] public double Inner { get; set; }
            [JsonProperty("outer")] public double Outer { get; set; }
        }

        #region Sharing
        /// <param name="isSmall">For links. Leaves out the figures that make no difference to the map.</param>
        public static List<SharedBody> Create(IReadOnlyCollection<MapBody> bodies, bool isSmall = false)
        {
            var known = bodies.Where(x => x.SemiMajorAxis > 0).Select(x => x.Id).ToHashSet();
            List<SharedBody> ret = [.. bodies.Select(x => Create(x, known, isSmall ? 2 : 3))];
            if (!isSmall)
                return ret;

            foreach (var (shared, body) in ret.Zip(bodies))
            {
                // Only to tell which two bodies are the pair
                if (!body.IsStar && body.Parents is not [{ Type: MapParentType.Barycentre }, ..])
                    shared.Mass = 0;
            }

            // Moons are numbered in order, so they hardly ever need their orbits
            var orbits = ret.Select(x => (x.Orbit, x.Period, x.Distance)).ToList();
            foreach (var (shared, body) in ret.Zip(bodies))
            {
                if (body.Parents.Any(x => x.Type == MapParentType.Planet))
                    (shared.Orbit, shared.Period, shared.Distance) = (0, 0, 0);
            }
            if (!IsSameMap(ret, bodies))
            {
                foreach (var (shared, orbit) in ret.Zip(orbits))
                    (shared.Orbit, shared.Period, shared.Distance) = orbit;
            }
            return ret;
        }

        /// <summary>Whether everything is still in the same order and paired up the same.</summary>
        private static bool IsSameMap(IEnumerable<SharedBody> shared, IEnumerable<MapBody> bodies)
        {
            var empty = new ColonyPlan();
            var (a, b) = (SystemMapLayout.Create(shared.Select(x => x.ToMapBody(empty))), SystemMapLayout.Create(bodies));
            return a.Lines.Count == b.Lines.Count && a.Items.Select(x => (x.Type, x.Body.Id)).SequenceEqual(b.Items.Select(x => (x.Type, x.Body.Id)));
        }

        /// <param name="digits">For the sizes, which don't have to be exact.</param>
        private static SharedBody Create(MapBody body, HashSet<int> knownOrbits, int digits)
        {
            var barycentre = body.Parents is [{ Type: MapParentType.Barycentre }, ..] ? body.Parents[0].Id : (int?)null;
            // Only what makes a difference, as there can be a lot of bodies and links have to be short
            var ret = new SharedBody
            {
                Id = body.Id,
                Name = body.Name,
                Type = body.Type.ToString(),
                StarClass = body.StarClass,
                Parents = string.Join(' ', body.Parents.Select(x => $"{x.Type.ToString()[0]}{x.Id}")),
                Radius = Round(body.RadiusKm, digits),
                Mass = Round(body.Mass, barycentre is null ? 2 : 4),
                Orbit = Round(body.SemiMajorAxis, 3),
                Period = barycentre is null ? 0 : Round(body.OrbitalPeriodDays, 6),
                // Stars always have theirs, as a pair with no known orbit is placed by how far it is from its star. Far out that takes more digits
                Distance = body.IsStar || !knownOrbits.Contains(body.Id) || (barycentre is { } id && !knownOrbits.Contains(id)) ? Round(body.DistanceFromArrivalLs, body.DistanceFromArrivalLs < 10000 ? 4 : 7) : 0,
                // Cold gas giants look different
                Temperature = body.Type == MapBodyType.GasGiantClass1 ? Round(body.SurfaceTemperature, 3) : 0,
                Landable = body.Landable,
                HasAtmosphere = body.HasAtmosphere,
                Terraformable = body.Terraformable,
                IsGeological = body.IsGeological,
                IsBiological = body.IsBiological,
                TidallyLocked = body.TidallyLocked,
                Rings = body.Rings.Count == 0 ? null : [.. body.Rings.Select(x => new SharedRing { Type = x.Type.ToString(), Inner = Round(x.Inner, digits), Outer = Round(x.Outer, digits) })],
            };

            // The number of slots depends on these too, but few are near where it changes
            if (body.Landable && ConstructionSlots.GetSurfaceSlots(ret.ToMapBody(new())) != ConstructionSlots.GetSurfaceSlots(body))
            {
                ret.Radius = Round(body.RadiusKm, 8);
                ret.Temperature = Round(body.SurfaceTemperature, 8);
                ret.Gravity = Round(body.Gravity, 8);
            }
            return ret;
        }

        /// <summary>To a number of significant figures.</summary>
        private static double Round(double value, int digits)
        {
            return double.IsFinite(value) ? double.Parse(value.ToString($"G{digits}", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) : 0;
        }
        #endregion

        #region Reading
        /// <summary>These come from other people, so nothing in one can be trusted.</summary>
        /// <returns>False if it can't be used.</returns>
        public bool Clean()
        {
            Name = ColonyShare.Clean(Name, MaxNameLength);
            StarClass = ColonyShare.Clean(StarClass, MaxNameLength);
            Rings = Rings?.Where(x => x is { Inner: >= 0 and <= MaxRing, Outer: <= MaxRing } && x.Outer > x.Inner && TryRead<MapRingType>(x.Type, out _)).Take(MaxRings).ToList();

            return Id is > -MaxId * 100 and < MaxId
                   && TryRead<MapBodyType>(Type, out var type)
                   && type != MapBodyType.Unknown
                   && (type == MapBodyType.Belt) == Id < 0
                   && GetParents() is { } parents
                   && (type != MapBodyType.Belt || parents.Count > 0)
                   && new[] { Radius, Mass, Orbit, Period, Distance, Temperature, Gravity }.All(x => x is >= 0 and <= MaxNumber);
        }

        /// <returns>Null if they aren't right.</returns>
        private List<MapParent>? GetParents()
        {
            var ret = new List<MapParent>();
            foreach (var parent in (Parents ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                MapParentType? type = parent[0] switch
                {
                    'B' => MapParentType.Barycentre,
                    'S' => MapParentType.Star,
                    'P' => MapParentType.Planet,
                    _ => null,
                };
                if (type is not { } known || !int.TryParse(parent.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id >= MaxId || ret.Count == MaxParents)
                    return null;
                ret.Add(new(id, known));
            }
            return ret;
        }

        private static bool TryRead<T>(string? text, out T value) where T : struct, Enum => Enum.TryParse(text, out value) && Enum.IsDefined(value);

        private MapBody ToMapBody(ColonyPlan plan)
        {
            _ = TryRead<MapBodyType>(Type, out var type);
            return new()
            {
                Id = Id,
                Name = Name ?? string.Empty,
                Type = type,
                StarClass = StarClass ?? string.Empty,
                Parents = GetParents() ?? [],
                RadiusKm = Radius,
                Mass = Mass,
                SemiMajorAxis = Orbit,
                OrbitalPeriodDays = Period,
                DistanceFromArrivalLs = Distance,
                SurfaceTemperature = Temperature,
                Gravity = Gravity,
                Landable = Landable,
                HasAtmosphere = HasAtmosphere,
                Terraformable = Terraformable,
                IsGeological = IsGeological,
                IsBiological = IsBiological,
                TidallyLocked = TidallyLocked,
                Rings = [.. (Rings ?? []).Select(x => new MapRing(x!.Inner, x.Outer, Enum.Parse<MapRingType>(x.Type!)))],
                OrbitalSlots = plan.OrbitalSlots.TryGetValue(Id, out var orbital) ? orbital : null,
                KnownSurfaceSlots = plan.SurfaceSlots.TryGetValue(Id, out var surface) ? surface : null,
                OrbitalBuilds = Helpers.SystemMapHelper.GetOrbitalBuilds(plan, Id),
                SurfaceBuildCount = Helpers.SystemMapHelper.CountSurfaceBuilds(plan, Id),
            };
        }

        /// <summary>Adds those in the plan that nothing else is known about.</summary>
        public static List<MapBody> AddTo(List<MapBody> bodies, ColonyPlan plan)
        {
            if (plan.Bodies.Count == 0)
                return bodies;

            var known = bodies.Select(x => x.Id).ToHashSet();
            var missing = plan.Bodies.Where(x => !known.Contains(x.Id)).Select(x => x.ToMapBody(plan)).ToList();
            if (missing.Count == 0)
                return bodies;

            // Belts go after their star
            List<MapBody> all = [.. bodies.Concat(missing).OrderBy(x => x is { Type: MapBodyType.Belt, Parents.Count: > 0 } ? x.Parents[0].Id : x.Id).ThenBy(x => x.Type == MapBodyType.Belt)];
            return HasLoop(all) ? bodies : all;
        }

        /// <summary>Whether something ends up orbiting itself, which can't be drawn. The same for far more moons of moons than there could be.</summary>
        private static bool HasLoop(IEnumerable<MapBody> bodies)
        {
            var links = new Dictionary<int, HashSet<int>>();
            foreach (var body in bodies)
            {
                var child = body.Id;
                foreach (var parent in body.Parents)
                {
                    if (!links.TryGetValue(child, out var parents))
                        links[child] = parents = [];
                    parents.Add(parent.Id);
                    child = parent.Id;
                }
            }

            // Take away whatever has nothing left to orbit until only loops remain
            for (var depth = 0; links.Count > 0; depth++)
            {
                var done = links.Where(x => !x.Value.Any(links.ContainsKey)).Select(x => x.Key).ToList();
                if (done.Count == 0 || depth == MaxParents)
                    return true;
                foreach (var id in done)
                    links.Remove(id);
            }
            return false;
        }
        #endregion
    }
}
