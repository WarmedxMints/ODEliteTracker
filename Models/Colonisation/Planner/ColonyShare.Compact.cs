using System.Globalization;

namespace ODEliteTracker.Models.Colonisation.Planner
{
    /// <summary>
    /// The same as the JSON but much shorter, for links and codes. There is a line for each property with its value for every build or body,
    /// as things that are alike pack well together. What can be worked out from the rest is left out.
    /// The web page reads this too, so change <c>expand</c> there with it, and <see cref="Version"/> if older ones couldn't read it.
    /// </summary>
    public static partial class ColonyShare
    {
        private const int CompactLines = 27;
        /// <summary>The last line, to know that nothing is missing.</summary>
        private const string CompactEnd = ".";
        /// <summary>Starts parents that can't be worked out from the parent's own.</summary>
        private const char AllParents = '=';
        /// <summary>Starts a name that goes after the one of what it orbits. Names never have this in them.</summary>
        private const char AfterParent = '\u0001';
        private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";

        // Saved by where they are in these, so only add to the end
        private static readonly string[] statuses = ["Planned", "Building", "Built"];
        private static readonly string[] ringTypes = ["Rocky", "Icy", "Metallic", "MetalRich"];
        private static readonly string[] bodyTypes =
        [
            "Barycentre", "Belt", "Star", "NeutronStar", "WhiteDwarf", "BlackHole", "MetalRich", "HighMetalContent", "Rocky", "RockyIce", "Icy", "EarthLike",
            "WaterWorld", "AmmoniaWorld", "WaterGiant", "GasGiantWaterLife", "GasGiantAmmoniaLife", "GasGiantClass1", "GasGiantClass2", "GasGiantClass3",
            "GasGiantClass4", "GasGiantClass5", "HeliumGasGiant",
        ];

        #region Writing
        private static string Compact(SharedPlan plan)
        {
            var builds = (plan.Builds ?? []).OfType<SharedBuild>().ToList();
            var bodies = (plan.Bodies ?? []).OfType<SharedBody>().Where(x => bodyTypes.Contains(x.Type)).ToList();
            var byId = bodies.ToDictionary(x => x.Id);
            var kinds = builds.Select(x => (x.Build, x.Type)).Distinct().ToList();

            string[] lines =
            [
                Version.ToString(CultureInfo.InvariantCulture),
                Clean(plan.System),
                plan.Address.ToString(CultureInfo.InvariantCulture),
                plan.Reserves ?? string.Empty,
                plan.IsClosed ? "1" : string.Empty,
                string.Join('\t', kinds.Select(x => $"{x.Build}\t{Clean(x.Type)}")),
                string.Join(',', builds.Select(x => kinds.IndexOf((x.Build, x.Type)))),
                string.Concat(builds.Select(x => Letters[Array.IndexOf(statuses, x.Status) + (x.IsGuess == true ? statuses.Length : 0)])),
                string.Join(',', builds.Select(x => x.BodyId?.ToString(CultureInfo.InvariantCulture))),
                string.Join('\t', builds.Select(x => Clean(x.Name))),
                string.Join('\t', builds.Select(x => x.BodyId is { } id && byId.TryGetValue(id, out var body) && x.Body == GetBuildBodyName(body) ? string.Empty : Clean(x.Body))),
                WriteSlots(plan.OrbitalSlots),
                WriteSlots(plan.SurfaceSlots),
                string.Join(',', bodies.Select((x, i) => (x.Id - (i == 0 ? 0 : bodies[i - 1].Id)).ToString(CultureInfo.InvariantCulture))),
                string.Join(',', bodies.Select(x => WriteParents(x, byId))),
                string.Join('\t', bodies.Select(x => WriteName(x, byId))),
                string.Concat(bodies.Select(x => Letters[Array.IndexOf(bodyTypes, x.Type)])),
                string.Join('\t', bodies.Select(x => Clean(x.StarClass))),
                string.Concat(bodies.Select(x => Letters[(x.Landable ? 1 : 0) | (x.HasAtmosphere ? 2 : 0) | (x.Terraformable ? 4 : 0) | (x.IsGeological ? 8 : 0) | (x.IsBiological ? 16 : 0) | (x.TidallyLocked ? 32 : 0)])),
                WriteNumbers(x => x.Radius),
                WriteNumbers(x => x.Mass),
                WriteNumbers(x => x.Orbit),
                WriteNumbers(x => x.Period),
                WriteNumbers(x => x.Distance),
                // Few have these
                $"{WriteNumbers(x => x.Temperature)};{WriteNumbers(x => x.Gravity)}",
                string.Join(',', bodies.Select(x => string.Join(' ', (x.Rings ?? []).Select(y => $"{Letters[Array.IndexOf(ringTypes, y!.Type)]}{WriteNumber(y.Inner)}/{WriteNumber(y.Outer)}")))),
                CompactEnd,
            ];
            return string.Join('\n', lines);

            string WriteNumbers(Func<SharedBody, double> get) => string.Join(',', bodies.Select(x => WriteNumber(get(x))));
        }

        private static string WriteSlots(Dictionary<int, int>? slots)
        {
            return string.Join(',', (slots ?? []).OrderBy(x => x.Key).Select(x => string.Create(CultureInfo.InvariantCulture, $"{x.Key}:{x.Value}")));
        }

        private static string WriteNumber(double value)
        {
            if (value == 0)
                return string.Empty;

            var text = value.ToString("R", CultureInfo.InvariantCulture);
            var power = value.ToString("0.################e0", CultureInfo.InvariantCulture);
            return power.Length < text.Length && double.Parse(power, CultureInfo.InvariantCulture) == value ? power : text;
        }

        private static string WriteParents(SharedBody body, Dictionary<int, SharedBody> byId)
        {
            var all = body.Parents ?? string.Empty;
            if (all.Length == 0)
                return string.Empty;

            var nearest = all.Split(' ')[0];
            var others = byId.TryGetValue(ReadParentId(nearest), out var parent) ? parent.Parents : null;
            return (string.IsNullOrEmpty(others) ? nearest : $"{nearest} {others}") == all ? nearest : AllParents + all;
        }

        private static string WriteName(SharedBody body, Dictionary<int, SharedBody> byId)
        {
            var name = Clean(body.Name);
            foreach (var id in (body.Parents ?? string.Empty).Split(' ').Select(ReadParentId))
            {
                if (byId.TryGetValue(id, out var parent) && Clean(parent.Name) is { Length: > 0 } start)
                    return name.StartsWith(start + " ", StringComparison.Ordinal) ? AfterParent + name[(start.Length + 1)..] : name;
            }
            return name;
        }
        #endregion

        #region Reading
        /// <summary>This comes from other people too, so what it returns has to be checked like the JSON.</summary>
        /// <exception cref="FormatException">Something is missing.</exception>
        private static SharedPlan Expand(string text)
        {
            var lines = text.Split('\n');
            if (!int.TryParse(lines[0], NumberStyles.None, CultureInfo.InvariantCulture, out var version))
                throw new FormatException("Not a plan");
            if (version != Version)
                return new() { Format = Format, Version = version };
            if (lines.Length != CompactLines || lines[^1] != CompactEnd)
                throw new FormatException("Part of the plan is missing");

            var bodies = ExpandBodies(lines);
            var bodyNames = bodies.DistinctBy(x => x.Id).ToDictionary(x => x.Id, GetBuildBodyName);
            return new()
            {
                Format = Format,
                Version = version,
                System = lines[1],
                Address = ulong.Parse(lines[2], NumberStyles.None, CultureInfo.InvariantCulture),
                Reserves = lines[3],
                IsClosed = lines[4] == "1",
                Builds = ExpandBuilds(lines, bodyNames),
                OrbitalSlots = ExpandSlots(lines[11]),
                SurfaceSlots = ExpandSlots(lines[12]),
                Bodies = [.. bodies],
            };
        }

        private static List<SharedBuild?> ExpandBuilds(string[] lines, Dictionary<int, string> bodyNames)
        {
            // One more than there can be, so that too many still are
            var count = Math.Min(lines[7].Length, MaxBuilds + 1);
            var kinds = lines[5].Split('\t');
            var (kind, id, name, body) = (Split(lines[6], ',', count), Split(lines[8], ',', count), Split(lines[9], '\t', count), Split(lines[10], '\t', count));

            var ret = new List<SharedBuild?>();
            for (var i = 0; i < count; i++)
            {
                var index = ReadInt(kind[i]);
                var status = Letters.IndexOf(lines[7][i]);
                if (index < 0 || index * 2L + 1 >= kinds.Length || status < 0 || status >= statuses.Length * 2)
                    throw new FormatException("Not a build");

                int? bodyId = id[i].Length == 0 ? null : ReadInt(id[i]);
                ret.Add(new()
                {
                    Build = kinds[index * 2],
                    Type = kinds[index * 2 + 1],
                    Status = statuses[status % statuses.Length],
                    IsGuess = status >= statuses.Length,
                    BodyId = bodyId,
                    Body = body[i].Length == 0 && bodyId is { } known ? bodyNames.GetValueOrDefault(known) : body[i],
                    Name = name[i],
                });
            }
            return ret;
        }

        private static List<SharedBody> ExpandBodies(string[] lines)
        {
            if (lines[13].Length == 0)
                return [];

            var ids = lines[13].Split(',');
            var count = Math.Min(ids.Length, MaxBodies);
            var other = lines[24].Split(';');
            if (lines[16].Length < count || lines[18].Length < count || other.Length != 2)
                throw new FormatException("Not enough bodies");

            var (parents, names, stars, rings) = (Split(lines[14], ',', count), Split(lines[15], '\t', count), Split(lines[17], '\t', count), Split(lines[25], ',', count));
            double[][] numbers = [.. new[] { lines[19], lines[20], lines[21], lines[22], lines[23], other[0], other[1] }.Select(x => Split(x, ',', count).Select(ReadNumber).ToArray())];

            var ret = new List<SharedBody>();
            var byId = new Dictionary<int, int>();
            var last = 0;
            for (var i = 0; i < count; i++)
            {
                last = unchecked(last + ReadInt(ids[i]));
                byId.TryAdd(last, i);
                var (type, flags) = (Letters.IndexOf(lines[16][i]), Letters.IndexOf(lines[18][i]));
                ret.Add(new()
                {
                    Id = last,
                    // One this version doesn't know is left out later
                    Type = type >= 0 && type < bodyTypes.Length ? bodyTypes[type] : null,
                    StarClass = stars[i],
                    Radius = numbers[0][i],
                    Mass = numbers[1][i],
                    Orbit = numbers[2][i],
                    Period = numbers[3][i],
                    Distance = numbers[4][i],
                    Temperature = numbers[5][i],
                    Gravity = numbers[6][i],
                    Landable = (flags & 1) != 0,
                    HasAtmosphere = (flags & 2) != 0,
                    Terraformable = (flags & 4) != 0,
                    IsGeological = (flags & 8) != 0,
                    IsBiological = (flags & 16) != 0,
                    TidallyLocked = (flags & 32) != 0,
                    Rings = rings[i].Length == 0 ? null : [.. rings[i].Split(' ').Select(ReadRing)],
                });
            }

            for (var i = 0; i < count; i++)
                ret[i].Parents = ExpandParents(i, parents, byId);

            var isDone = new bool[count];
            for (var i = 0; i < count; i++)
                ExpandName(i);
            return ret;

            string ExpandName(int i)
            {
                if (isDone[i])
                    return ret[i].Name!;

                // First, in case something orbits itself
                isDone[i] = true;
                var name = names[i];
                if (name.StartsWith(AfterParent))
                {
                    var start = ret[i].Parents!.Split(' ').Select(x => byId.TryGetValue(ReadParentId(x), out var parent) ? ExpandName(parent) : string.Empty).FirstOrDefault(x => x.Length > 0);
                    name = $"{start} {name[1..]}";
                }
                return ret[i].Name = Clean(name);
            }
        }

        private static string ExpandParents(int body, string[] parents, Dictionary<int, int> byId)
        {
            var ret = new List<string>();
            // One more than there can be, so that too many still are
            while (ret.Count <= SharedBody.MaxParents && parents[body] is { Length: > 0 } parent)
            {
                if (parent[0] == AllParents)
                {
                    ret.Add(parent[1..]);
                    break;
                }
                ret.Add(parent);
                if (!byId.TryGetValue(ReadParentId(parent), out body))
                    break;
            }
            return string.Join(' ', ret);
        }

        private static Dictionary<int, int> ExpandSlots(string text)
        {
            var ret = new Dictionary<int, int>();
            foreach (var slot in text.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                if (slot.Split(':') is not [var id, var count])
                    throw new FormatException("Not a slot");
                ret[ReadInt(id)] = ReadInt(count);
            }
            return ret;
        }

        private static string[] Split(string text, char separator, int count)
        {
            var ret = text.Split(separator);
            return ret.Length >= count ? ret : throw new FormatException("Not enough values");
        }

        private static SharedBody.SharedRing ReadRing(string text)
        {
            var type = Letters.IndexOf(text.Length > 0 ? text[0] : ' ');
            return text.Length > 0 && text[1..].Split('/') is [var inner, var outer]
                ? new() { Type = type >= 0 && type < ringTypes.Length ? ringTypes[type] : null, Inner = ReadNumber(inner), Outer = ReadNumber(outer) }
                : throw new FormatException("Not a ring");
        }

        private static int ReadInt(string text)
        {
            return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ret) ? ret : throw new FormatException("Not a number");
        }

        private static double ReadNumber(string text)
        {
            return text.Length == 0 ? 0 : double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var ret) ? ret : throw new FormatException("Not a number");
        }

        /// <returns>One that nothing has if it isn't right.</returns>
        private static int ReadParentId(string parent)
        {
            return parent.Length > 1 && int.TryParse(parent.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var ret) ? ret : int.MinValue;
        }
        #endregion
    }
}
