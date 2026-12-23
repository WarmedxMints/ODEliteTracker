using Newtonsoft.Json;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODMVVM.Colonisation;

namespace ODEliteTracker.Models.Colonisation.Planner
{
    /// <summary>One build in a plan, as it is saved.</summary>
    public sealed class ColonyPlanBuild
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public ColonisationBuild Build { get; set; }
        /// <summary>Which of those it is, as in the build stats.</summary>
        public string Type { get; set; } = string.Empty;
        public int? BodyId { get; set; }
        /// <summary>From whoever shared the plan, for until the user has scanned the body.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string? BodyName { get; set; }
        public ColonyBuildStatus Status { get; set; }
        public string Name { get; set; } = string.Empty;
        /// <summary>True when the journal doesn't say which type it is, until the user picks one.</summary>
        public bool IsGuess { get; set; }
    }

    /// <summary>What a commander has built and wants to build in one system.</summary>
    public sealed class ColonyPlan
    {
        public ulong SystemAddress { get; set; }
        public string SystemName { get; set; } = string.Empty;
        /// <summary>In the order they are to be built.</summary>
        public List<ColonyPlanBuild> Builds { get; set; } = [];
        /// <summary>By body. There is no known way to work these out, so they are counted from the game's map.</summary>
        public Dictionary<int, int> OrbitalSlots { get; set; } = [];
        /// <summary>Only where the game has a different number to the one worked out.</summary>
        public Dictionary<int, int> SurfaceSlots { get; set; } = [];

        /// <summary>From whoever shared the plan, for any that the user and the websites don't know.</summary>
        public List<SharedBody> Bodies { get; set; } = [];
        /// <summary>From them too.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public ColonyReserves? Reserves { get; set; }
        public bool ShouldSerializeBodies() => Bodies.Count > 0;

        public Dictionary<int, int> GetSlots(bool surface) => surface ? SurfaceSlots : OrbitalSlots;

        /// <summary>Anything started comes before anything only planned.</summary>
        public void SortByStarted()
        {
            Builds = [.. Builds.OrderBy(x => x.Status == ColonyBuildStatus.Planned)];
        }

        /// <summary>Adds what is found in the journals, keeping whatever the user has changed.</summary>
        /// <returns>How many are new, and how many of those in the plan have moved on.</returns>
        public (int Added, int Updated) Merge(IReadOnlyList<ColonyPlanBuild> found)
        {
            var added = 0;
            var updated = 0;
            // One planned build can't stand for two real ones
            var used = new HashSet<ColonyPlanBuild>();

            foreach (var build in found)
            {
                var known = Builds.Find(x => !used.Contains(x) && x.Name.Length > 0 && string.Equals(x.Name, build.Name, StringComparison.OrdinalIgnoreCase))
                            ?? Builds.Find(x => !used.Contains(x) && x.Status == ColonyBuildStatus.Planned && x.Name.Length == 0
                                                && x.Build == build.Build && x.BodyId == build.BodyId && (build.IsGuess || x.Type == build.Type));
                if (known is null)
                {
                    used.Add(build);
                    var started = Builds.FindIndex(x => x.Status == ColonyBuildStatus.Planned);
                    Builds.Insert(started < 0 ? Builds.Count : started, build);
                    added++;
                    continue;
                }

                used.Add(known);
                var before = (known.Name, known.Status, known.Build, known.Type, known.BodyId, known.IsGuess);
                known.Name = build.Name;
                known.BodyId ??= build.BodyId;
                if (build.Status > known.Status)
                    known.Status = build.Status;
                if (known.IsGuess)
                {
                    known.Build = build.Build;
                    known.Type = build.Type;
                    known.IsGuess = build.IsGuess;
                }
                if (before != (known.Name, known.Status, known.Build, known.Type, known.BodyId, known.IsGuess))
                    updated++;
            }

            SortByStarted();
            return (added, updated);
        }

        /// <summary>Adds what someone else has, keeping everything that is here already.</summary>
        /// <returns>How many are new.</returns>
        public int AddShared(ColonyPlan shared)
        {
            // The same one can't stand for two of theirs. Those with the same name go first, so nothing else is taken for them
            var used = new HashSet<ColonyPlanBuild>();
            var left = shared.Builds.Where(x => !Match(x, y => y.Name.Length > 0 && string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase))).ToList();
            var added = left.Where(x => !Match(x, y => (x.Name.Length == 0 || y.Name.Length == 0) && x.Build == y.Build && x.Type == y.Type && x.BodyId == y.BodyId)).ToList();

            Builds.AddRange(added);
            foreach (var (body, slots) in shared.OrbitalSlots)
                OrbitalSlots.TryAdd(body, slots);
            foreach (var (body, slots) in shared.SurfaceSlots)
                SurfaceSlots.TryAdd(body, slots);
            // Theirs are newer
            Bodies = [.. shared.Bodies.UnionBy(Bodies, x => x.Id)];
            Reserves = shared.Reserves ?? Reserves;

            SortByStarted();
            return added.Count;

            bool Match(ColonyPlanBuild build, Predicate<ColonyPlanBuild> isSame)
            {
                if (Builds.Find(x => !used.Contains(x) && isSame(x)) is not { } known)
                    return false;

                used.Add(known);
                if (build.Status > known.Status)
                    known.Status = build.Status;
                if (known.Name.Length == 0)
                    known.Name = build.Name;
                if (known.BodyId is null)
                    (known.BodyId, known.BodyName) = (build.BodyId, build.BodyName);
                return true;
            }
        }

        [JsonIgnore]
        public bool IsEmpty => Builds.Count == 0 && OrbitalSlots.Count == 0 && SurfaceSlots.Count == 0;
    }
}
