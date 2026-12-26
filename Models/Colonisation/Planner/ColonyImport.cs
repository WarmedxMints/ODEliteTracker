using EliteJournalReader.Events;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Models.Colonisation.Builds;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODMVVM.Colonisation;
using ODMVVM.SystemMap;

namespace ODEliteTracker.Models.Colonisation.Planner
{
    /// <param name="Building">Construction sites, wherever they are.</param>
    public sealed record ColonyBuildCount(int Orbital, int Surface, int Building);

    /// <summary>
    /// Works out what is in a system from where the user has docked. The journal never says what a build is,
    /// so that comes from the materials it needed, and never which body a station is at, so that comes from its distance.
    /// Anything that wasn't docked at is only known from the signals on arrival, which give no more than its name.
    /// </summary>
    public sealed class ColonyImport(BuildStatsHelper buildStats)
    {
        /// <summary>Those there is nothing to tell the type of, which is most construction sites from before the game logged what they need.</summary>
        public IReadOnlyList<string> LeftOut { get; private set; } = [];

        /// <summary>Those that were docked at, but aren't among the latest signals.</summary>
        public IReadOnlyList<string> NotListed { get; private set; } = [];

        private const double MetresPerLs = 299_792_458;
        /// <summary>Stations around planets are closer than this, in ls.</summary>
        private const double MaxPlanetGap = 0.7;
        private const double MaxStarGap = 150;

        /// <summary>The claim is lost when the first port takes longer.</summary>
        private static readonly TimeSpan MaxPrimaryTime = TimeSpan.FromDays(28);

        private sealed class Site
        {
            public required string Name { get; set; }
            public DateTime FirstSeen { get; set; } = DateTime.MaxValue;
            public DateTime LastSeen { get; set; }
            public DateTime LastFinished { get; set; }
            public ulong MarketId { get; set; }
            public bool IsPrimary { get; set; }
            public bool IsSurface { get; set; }
            /// <summary>The game only lists what is finished among the signals.</summary>
            public bool HasSignal { get; set; }
            /// <summary>Only for those that weren't docked at.</summary>
            public string? SignalType { get; set; }
            public ColonyPlanBuild? Build { get; set; }
            public List<ColonyAssetInfo> Choices { get; set; } = [];
            public ColonisationConstructionDepotEvent.ColonisationConstructionDepotEventArgs? Depot { get; set; }
            /// <summary>The last time it was docked at when finished.</summary>
            public JObject? Finished { get; set; }
            public bool IsBuilt => HasSignal || Finished is not null || Depot is { ConstructionComplete: true } or { ConstructionProgress: >= 1 };
            /// <summary>Null if only the distance is known.</summary>
            public int? BodyId { get; set; }
            public List<(DateTime Time, double Distance)> Distances { get; } = [];
        }

        /// <param name="commanders">The journal of each commander who might have been there, oldest first.</param>
        public List<ColonyPlanBuild> Create(ulong systemAddress, IEnumerable<IEnumerable<JObject>> commanders, IReadOnlyList<MapBody> bodies)
        {
            var (known, undocked, latest) = ReadSites(systemAddress, commanders);
            var system = new ColonySystem(bodies);
            var orbits = new SystemOrbits(bodies);
            foreach (var site in known)
                site.BodyId ??= FindBody(site, bodies, orbits);

            known = JoinRenamed(known);
            JoinPrimary(known, undocked, latest);
            NotListed = [.. known.Where(x => latest is not null && !x.IsSurface && x.LastSeen < latest.Time && !latest.Types.ContainsKey(x.Name)
                                             && (x.Finished is not null || x.HasSignal || x.Depot is { ConstructionComplete: true }))
                                 .Select(x => x.Name)];
            known.AddRange(undocked);
            // The order decides which port the others on a body support
            known = [.. known.OrderByDescending(x => x.IsPrimary).ThenBy(x => x.FirstSeen)];

            var ret = new List<ColonyPlanBuild>();
            foreach (var site in known)
            {
                site.Choices = GetChoices(site, system);
                if (site.Choices.FirstOrDefault() is not { } asset)
                    continue;

                ret.Add(site.Build = new()
                {
                    Build = asset.Build,
                    Type = asset.Name,
                    BodyId = site.BodyId,
                    Name = site.Name,
                    IsGuess = site.Choices.Count > 1,
                    Status = site.IsBuilt ? ColonyBuildStatus.Built : ColonyBuildStatus.Building,
                });
            }

            LeftOut = [.. known.Where(x => x.Build is null && x.Name != ColonisationShip).Select(x => x.Name)];
            PickTypes([.. known.Where(x => x.Build is not null)], system);
            return ret;
        }

        /// <summary>How much there is in a system, without working out what each of them is or where.</summary>
        public static ColonyBuildCount Count(ulong systemAddress, IEnumerable<IEnumerable<JObject>> commanders)
        {
            var (known, undocked, latest) = ReadSites(systemAddress, commanders);
            known = JoinRenamed(known);
            JoinPrimary(known, undocked, latest);
            known.AddRange(undocked);

            var built = known.Where(x => x.IsBuilt).ToList();
            return new(built.Count(x => !x.IsSurface), built.Count(x => x.IsSurface), known.Count - built.Count);
        }

        private const string ColonisationShip = "System Colonisation Ship";

        /// <returns>What was docked at, what is only known from the signals, and the latest of those.</returns>
        private static (List<Site> Docked, List<Site> Undocked, SignalList? Latest) ReadSites(ulong systemAddress, IEnumerable<IEnumerable<JObject>> commanders)
        {
            var sites = new Dictionary<string, Site>(StringComparer.OrdinalIgnoreCase);
            var signals = new List<SignalList>();
            var settlements = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var events in commanders)
                ReadEvents(systemAddress, events, sites, signals, settlements);

            foreach (var name in signals.SelectMany(x => x.Types.Keys))
            {
                if (sites.TryGetValue(GetName(name), out var listed))
                    listed.HasSignal = true;
            }

            var latest = GetLatest(signals);
            var undocked = GetNotDocked(latest, signals, [.. sites.Keys], settlements).ToList();
            return ([.. sites.Values.Where(x => x.Depot is not { ConstructionFailed: true } || x.Finished is not null)], undocked, latest);
        }

        #region Signals
        private sealed record SignalList(DateTime Time, Dictionary<string, string> Types);

        private static SignalList? ReadSignals(JObject evt)
        {
            var ret = new SignalList(evt.Value<DateTime>("timestamp"), new(StringComparer.OrdinalIgnoreCase));
            foreach (var item in evt["Signals"] ?? new JArray())
            {
                if (item.Value<string>("SignalName") is { Length: > 0 } name && name[0] != '$'
                    && item.Value<string>("SignalType") is { } type && (type is "Installation" or "Outpost" || type.StartsWith("Station") && type != "StationMegaShip"))
                {
                    ret.Types[name] = type;
                }
            }
            return ret.Types.Count > 0 ? ret : null;
        }

        /// <summary>
        /// Many lists only have a part of what is there, and older ones have names that were changed since.
        /// So this is the last one that is nearly as long as the longest, and any after it.
        /// </summary>
        private static SignalList? GetLatest(List<SignalList> signals)
        {
            if (signals.Count == 0)
                return null;

            var enough = signals.Max(x => x.Types.Count) * 0.8;
            var sorted = signals.OrderBy(x => x.Time).ToList();
            var start = sorted.FindLastIndex(x => x.Types.Count >= enough);
            var ret = new SignalList(sorted[start].Time, new(StringComparer.OrdinalIgnoreCase));
            foreach (var item in sorted.Skip(start).SelectMany(x => x.Types))
                ret.Types[GetName(item.Key)] = item.Key == GetName(item.Key) ? item.Value : SurfaceSite;
            return ret;
        }

        private const string SurfaceSite = "SurfaceSite";

        private static IEnumerable<Site> GetNotDocked(SignalList? latest, List<SignalList> signals, IReadOnlyCollection<string> docked, Dictionary<string, int> settlements)
        {
            var dockedAt = docked.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, type) in latest?.Types ?? [])
            {
                if (dockedAt.Contains(name))
                    continue;

                // The game calls settlements installations too
                var isSettlement = settlements.TryGetValue(name, out var body);
                yield return new()
                {
                    Name = name,
                    FirstSeen = signals.Where(x => x.Types.Keys.Any(y => string.Equals(GetName(y), name, StringComparison.OrdinalIgnoreCase))).Min(x => x.Time),
                    HasSignal = true,
                    IsSurface = isSettlement || type == SurfaceSite,
                    SignalType = isSettlement ? SurfaceSite : type,
                    BodyId = isSettlement ? body : null,
                };
            }
        }

        private static bool IsSignalType(ColonyAssetInfo info, string type) => type switch
        {
            SurfaceSite => info.Asset.IsSurface,
            "Installation" => info.Asset.Kind == ColonyAssetKind.Installation,
            "Outpost" => info.Asset.Kind == ColonyAssetKind.Outpost,
            "StationCoriolis" => IsStationType(info, "Coriolis"),
            "StationONeilOrbis" or "StationONeilCylinder" => IsStationType(info, "Orbis"),
            "StationBernalSphere" => IsStationType(info, "Ocellus"),
            "StationDodec" => IsStationType(info, "Dodec"),
            "StationAsteroid" => IsStationType(info, "AsteroidBase"),
            _ => info.Asset.Kind == ColonyAssetKind.Starport,
        };
        #endregion

        private static void ReadEvents(ulong systemAddress, IEnumerable<JObject> events, Dictionary<string, Site> sites, List<SignalList> signals, Dictionary<string, int> settlementNames)
        {
            Site? docked = null;
            ulong dockedMarket = 0;
            var settlements = new Dictionary<ulong, int>();

            foreach (var evt in events)
            {
                switch (evt.Value<string>("event"))
                {
                    case "ApproachSettlement":
                        if (evt.Value<ulong>("SystemAddress") != systemAddress || evt.Value<int?>("BodyID") is not { } body)
                            break;
                        if (evt.Value<ulong?>("MarketID") is { } settlement)
                            settlements[settlement] = body;
                        if (evt.Value<string>("Name") is { Length: > 0 } settlementName)
                            settlementNames[GetName(settlementName)] = body;
                        break;
                    // The journal has one event for each signal, but they are merged when they are stored
                    case "FSSSignalsDiscovered":
                        if (evt.Value<ulong>("SystemAddress") == systemAddress && ReadSignals(evt) is { } list)
                            signals.Add(list);
                        break;
                    case "Docked":
                        docked = null;
                        dockedMarket = evt.Value<ulong>("MarketID");
                        if (evt.Value<ulong>("SystemAddress") != systemAddress || evt.Value<string>("StationType") is "FleetCarrier" or "MegaShip")
                            break;

                        docked = AddDocking(evt, sites);
                        if (settlements.TryGetValue(dockedMarket, out var known))
                            docked.BodyId = known;
                        break;
                    case "ColonisationConstructionDepot":
                        // These don't say where they are, and the IDs are used again in other systems
                        if (docked is not null && dockedMarket == evt.Value<ulong>("MarketID"))
                            docked.Depot = evt.ToObject<ColonisationConstructionDepotEvent.ColonisationConstructionDepotEventArgs>();
                        break;
                }
            }
        }

        private static string GetName(string constructionSite) => constructionSite.Split([':', ';']).Last().Trim();

        private static Site AddDocking(JObject evt, Dictionary<string, Site> sites)
        {
            var fullName = evt.Value<string>("StationName") ?? string.Empty;
            // The second is how it was written until April 2025
            var isShip = fullName.Contains("ColonisationShip", StringComparison.OrdinalIgnoreCase) || fullName == ColonisationShip;
            var isDepot = isShip || fullName.Contains("Construction Site", StringComparison.OrdinalIgnoreCase);
            var name = isDepot ? GetName(fullName) : fullName;
            var type = evt.Value<string>("StationType");

            if (!sites.TryGetValue(name, out var ret))
                sites.Add(name, ret = new() { Name = name });

            var time = evt.Value<DateTime>("timestamp").ToUniversalTime();
            if (time < ret.FirstSeen)
                ret.FirstSeen = time;
            if (time > ret.LastSeen)
                ret.LastSeen = time;

            ret.IsPrimary |= isShip;
            ret.IsSurface |= type is "PlanetaryConstructionDepot" or "CraterOutpost" or "CraterPort" or "OnFootSettlement";
            if (evt.Value<double?>("DistFromStarLS") is { } distance)
                ret.Distances.Add((time, distance));

            if (!isDepot && time >= ret.LastFinished)
            {
                ret.Finished = evt;
                ret.LastFinished = time;
                ret.MarketId = evt.Value<ulong>("MarketID");
            }
            return ret;
        }

        /// <summary>A station keeps its ID when it is given another name.</summary>
        private static List<Site> JoinRenamed(List<Site> sites)
        {
            var ret = sites.Where(x => x.Finished is null).ToList();
            foreach (var group in sites.Where(x => x.Finished is not null).GroupBy(x => x.MarketId))
            {
                var latest = group.MaxBy(x => x.LastFinished)!;
                latest.FirstSeen = group.Min(x => x.FirstSeen);
                latest.Depot ??= group.FirstOrDefault(x => x.Depot is not null)?.Depot;
                latest.BodyId ??= group.FirstOrDefault(x => x.BodyId is not null)?.BodyId;
                ret.Add(latest);
            }
            return ret;
        }

        /// <summary>The primary port is built from the colonisation ship, and only gets its own name once it is finished.</summary>
        private static void JoinPrimary(List<Site> sites, List<Site> undocked, SignalList? latest)
        {
            var ship = sites.Find(x => x.IsPrimary);
            var candidates = sites.Where(x => x != ship && x.Depot is null && !x.IsSurface && x.Finished is not null);
            // Any other port in space had a construction site with its name, but it might not have been docked at
            var port = candidates.Where(x => ship?.BodyId is null || x.BodyId is null || x.BodyId == ship.BodyId).MinBy(x => x.FirstSeen);

            if (port is null && ship is not null
                && undocked.Where(x => !x.IsSurface && x.SignalType != "Installation").MinBy(x => x.FirstSeen) is { } listed)
            {
                port = listed;
                // This one is among the signals before it is finished, but there is a limit to how long that can take
                port.HasSignal = latest?.Time.ToUniversalTime() > ship.FirstSeen + MaxPrimaryTime;
            }

            if (port is null)
                return;

            port.IsPrimary = true;
            if (ship is null)
                return;

            port.FirstSeen = ship.FirstSeen;
            port.Depot = ship.Depot;
            port.BodyId ??= ship.BodyId;
            sites.Remove(ship);
        }

        #region Body
        /// <summary>A docking gives the distance to within a few hundred metres, and where each body was at that time can be worked out.</summary>
        private static int? FindBody(Site site, IReadOnlyList<MapBody> bodies, SystemOrbits orbits)
        {
            if (site.Distances.Count == 0 || bodies.FirstOrDefault(x => x.IsStar && x.DistanceFromArrivalLs == 0) is not { } arrival || orbits.Find(arrival.Id) is not { } centre)
                return null;

            // Many visits won't tell more than a few spread over the time
            var step = Math.Max(site.Distances.Count / 12, 1);
            var visits = site.Distances.Where((_, i) => i % step == 0).Select(x => (x.Time, x.Distance, Centre: centre.GetPosition(x.Time))).ToList();
            var gaps = new List<(MapBody Body, double Gap)>();

            foreach (var body in bodies.Where(x => x.IsPlanet || x.IsStar))
            {
                if (site.IsSurface && !body.Landable || orbits.Find(body.Id) is not { } orbit)
                    continue;

                var gap = visits.Average(x => Math.Abs(((orbit.GetPosition(x.Time) - x.Centre).Length / MetresPerLs) - x.Distance));
                if (gap < (body.IsStar ? MaxStarGap : MaxPlanetGap))
                    gaps.Add((body, gap));
            }

            // Anything close to a planet is at it, even if a star is not far away
            return gaps.OrderByDescending(x => x.Body.IsPlanet).ThenBy(x => x.Gap).Select(x => (int?)x.Body.Id).FirstOrDefault();
        }
        #endregion

        #region Type
        private List<ColonyAssetInfo> GetChoices(Site site, ColonySystem system)
        {
            var build = site.Depot is null
                ? ColonisationBuild.Unknown
                : buildStats.FindBuildType([.. site.Depot.ResourcesRequired.Select(x => new ConstructionResource(x))]);
            var choices = ColonyAssetCatalogue.All.Where(x => build == ColonisationBuild.Unknown
                                                              ? site.SignalType is { } signal ? IsSignalType(x, signal) : site.Finished is not null && x.Asset.IsSurface == site.IsSurface
                                                              : x.Build == ColonyAssetCatalogue.WithoutPrimary(build)).ToList();

            if (site.Finished is { } finished)
            {
                Narrow(x => IsStationType(x, finished.Value<string>("StationType")));
                Narrow(x => HasPads(x, finished["LandingPads"]));
                var economies = GetEconomies(finished);
                Narrow(x => HasEconomies(x, site, system, economies));
                // Whatever has more of its own is less likely to match by chance
                Narrow(x => x.Asset.UsesBodyEconomies == choices.Any(y => y.Asset.UsesBodyEconomies));
            }
            else if (build == ColonisationBuild.Unknown && site.IsSurface)
            {
                // Only flown past, so there is no more than its name
                if (GetSettlementEconomy(site.Name) is { } economy)
                    Narrow(x => x.Asset.Kind == ColonyAssetKind.Settlement && x.Asset.Economy == economy);
                // The first is what it is shown as, and there are more settlements than anything else
                choices = [.. choices.OrderByDescending(x => x.Asset.Kind == ColonyAssetKind.Settlement).ThenByDescending(x => x.Asset.Kind == ColonyAssetKind.Hub)];
            }

            return choices;

            // Something is better than nothing, as the user can change it
            void Narrow(Func<ColonyAssetInfo, bool> filter)
            {
                if (choices.Where(filter).ToList() is { Count: > 0 } left)
                    choices = left;
            }
        }

        // Words the game uses in the names of settlements, going by 3,100 that were docked at
        private static readonly Dictionary<ColonyEconomy, string[]> settlementWords = new()
        {
            [ColonyEconomy.Agriculture] = ["Agricultural", "Biosphere", "Botanical", "Conservatory", "Horticultural", "Hydroponics", "Nursery", "Nurseries", "Nutrition", "Nutritional", "Plantation", "Plantations"],
            [ColonyEconomy.Extraction] = ["Drilling", "Excavation", "Extraction", "Metallurgic", "Mineralogic", "Mining"],
            [ColonyEconomy.HighTech] = ["Analysis", "Analytics", "Astrophysics", "Biochemical", "Biological", "Genetics", "Genomics", "Laboratory", "Pharmacology", "Research"],
            [ColonyEconomy.Industrial] = ["Chemical", "Engineering", "Silo", "Synthetics", "Syntheticals"],
            [ColonyEconomy.Military] = ["Armament", "Armoury", "Arms", "Arsenal", "Barracks", "Bastion", "Command", "Defence", "Encampment", "Fort", "Fortification", "Fortress", "Garrison", "Military", "Stockade"],
            [ColonyEconomy.Tourism] = ["Boarding", "Hospitality", "Hostel", "Resort", "Tourism", "Visitor"],
        };
        /// <summary>Ports have these too, but only as the last word.</summary>
        private static readonly Dictionary<string, ColonyEconomy> sharedWords = new()
        {
            ["Cultivation"] = ColonyEconomy.Agriculture,
            ["Industrial"] = ColonyEconomy.Industrial,
            ["Manufacturing"] = ColonyEconomy.Industrial,
        };

        /// <summary>The names of settlements say what they do, such as Research Installation. Null if this one doesn't, or it isn't a settlement.</summary>
        private static ColonyEconomy? GetSettlementEconomy(string name)
        {
            // The first is someone's name
            var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).ToList();
            foreach (var word in words)
            {
                if (settlementWords.FirstOrDefault(x => x.Value.Contains(word)) is { Value: not null } found)
                    return found.Key;
                if (word != words[^1] && sharedWords.TryGetValue(word, out var shared))
                    return shared;
            }
            return null;
        }

        /// <summary>
        /// Several types can need the same materials, but each does something different to the ports in the system.
        /// The ones that come closest to what the game gave are used, and if that makes no difference it is left as a guess.
        /// </summary>
        private static void PickTypes(List<Site> sites, ColonySystem system)
        {
            var unsure = sites.Where(x => x.Choices.Count > 1 && x.BodyId is not null).ToList();
            var ports = sites.Where(x => x.Finished is not null && x.BodyId is not null && x.Choices[0].Asset.IsPort)
                             .Select(x => (Site: x, Economies: GetEconomies(x.Finished!)))
                             .Where(x => x.Economies.Count > 0)
                             .ToList();

            // One can depend on another, so it takes more than one go
            for (var pass = 0; pass < 3 && ports.Count > 0; pass++)
            {
                var changed = false;
                foreach (var site in unsure)
                {
                    var before = site.Build!.Type;
                    var results = new List<(ColonyAssetInfo Choice, double Difference)>();
                    foreach (var choice in site.Choices)
                    {
                        site.Build.Type = choice.Name;
                        results.Add((choice, GetDifference(sites, ports, system)));
                    }

                    var best = results.Min(x => x.Difference);
                    var closest = results.Where(x => x.Difference < best + 0.01).Select(x => x.Choice).ToList();
                    site.Build.Type = (closest.Find(x => x.Name == before) ?? closest[0]).Name;
                    site.Build.IsGuess = closest.Count > 1;
                    changed |= site.Build.Type != before;
                }

                if (!changed)
                    break;
            }
        }

        private static double GetDifference(List<Site> sites, List<(Site Site, Dictionary<ColonyEconomy, double> Economies)> ports, ColonySystem system)
        {
            var ret = 0d;
            foreach (var (port, economies) in ports)
            {
                // What was there when it was last docked at
                var then = sites.Where(x => x == port || x.FirstSeen <= port.LastFinished).Select(x => ToBuild(x.Build!)).ToList();
                var totals = ColonyPlanner.Evaluate(system, then).Ports.FirstOrDefault(x => x.Build.Id == port.Build!.Id)?.Totals ?? [];

                foreach (var economy in Enum.GetValues<ColonyEconomy>())
                {
                    var difference = economies.GetValueOrDefault(economy) - totals.FirstOrDefault(x => x.Economy == economy).Value;
                    // There can be builds the user knows nothing about, so having too little means less. The rules for agriculture have changed
                    ret += economy == ColonyEconomy.Agriculture ? Math.Abs(difference) / 4 : difference < 0 ? difference * -2 : difference;
                }
            }
            return ret;
        }

        public static ColonyBuild ToBuild(ColonyPlanBuild build)
        {
            return new(build.Id, ColonyAssetCatalogue.Find(build.Build, build.Type)!.Asset, build.BodyId, build.Status, build.Name);
        }

        private static bool IsStationType(ColonyAssetInfo info, string? type)
        {
            var kind = info.Asset.Kind;
            return type switch
            {
                "Coriolis" or "Orbis" or "Ocellus" or "Dodec" => info.Name.StartsWith(type),
                "AsteroidBase" => info.Asset.NeedsRings,
                "Outpost" => kind == ColonyAssetKind.Outpost,
                "CraterOutpost" => kind == ColonyAssetKind.SurfacePort && info.Asset.Tier == 1,
                "CraterPort" => kind == ColonyAssetKind.SurfacePort && info.Asset.Tier == 3,
                "OnFootSettlement" => kind == ColonyAssetKind.Settlement,
                // Also what a new port is called while its construction site is still there
                _ => info.Asset.IsPort,
            };
        }

        private static bool HasPads(ColonyAssetInfo info, JToken? pads)
        {
            return pads is not null && info.Stats.SubTypes.Any(x => x.SmallPads == pads.Value<int>("Small") && x.MediumPads == pads.Value<int>("Medium") && x.LargePads == pads.Value<int>("Large"));
        }

        public static Dictionary<ColonyEconomy, double> GetEconomies(JObject docked)
        {
            var ret = new Dictionary<ColonyEconomy, double>();
            foreach (var item in docked["StationEconomies"] ?? new JArray())
            {
                ColonyEconomy? economy = item.Value<string>("Name") switch
                {
                    "$economy_Agri;" => ColonyEconomy.Agriculture,
                    "$economy_Extraction;" => ColonyEconomy.Extraction,
                    "$economy_HighTech;" => ColonyEconomy.HighTech,
                    "$economy_Industrial;" => ColonyEconomy.Industrial,
                    "$economy_Military;" => ColonyEconomy.Military,
                    "$economy_Refinery;" => ColonyEconomy.Refinery,
                    "$economy_Service;" or "$economy_Contraband;" => ColonyEconomy.Contraband,
                    "$economy_Terraforming;" => ColonyEconomy.Terraforming,
                    "$economy_Tourism;" => ColonyEconomy.Tourism,
                    _ => null,
                };
                if (economy is { } known)
                    ret[known] = item.Value<double>("Proportion");
            }
            return ret;
        }

        /// <summary>Others add to these, so it can have more but not less.</summary>
        private static bool HasEconomies(ColonyAssetInfo info, Site site, ColonySystem system, Dictionary<ColonyEconomy, double> economies)
        {
            // Agriculture was changed after some of these were docked at
            var own = info.Asset.UsesBodyEconomies ? system.GetBodyEconomies(site.BodyId) : info.Asset.Economy is { } economy ? [economy] : [];
            return own.Count > 0 && own.All(x => economies.GetValueOrDefault(x) >= (x == ColonyEconomy.Agriculture ? 0.1 : system.GetStrength(site.BodyId, x, info.Asset.BaseStrength) - 0.01));
        }
        #endregion
    }
}
