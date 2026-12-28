using Newtonsoft.Json;
using ODEliteTracker.Models.Engineering;
using ODEliteTracker.ViewModels.ModelViews.Colonisation;
using ODMVVM.Colonisation;
using ODMVVM.SystemMap;
using System.Buffers.Text;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace ODEliteTracker.Models.Colonisation.Planner
{
    /// <summary>
    /// Turns a plan into something another commander can import: a file, a code to paste in a chat such as "ODETPLAN1-abc123;",
    /// or a link to a web page that passes it on to the app. All three have the same in them: JSON in a file, and a shorter
    /// form of it for the others, packed with zlib as that is what web pages can unpack.
    /// </summary>
    public static partial class ColonyShare
    {
        /// <summary>Chats only make web links clickable, so this page has a button with the odet link. Everything after the # stays in the browser.</summary>
        public const string PageUrl = "https://odelitetracker.github.io/plan/";

        private const string Format = "ODEliteTracker colony plan";
        private const int Version = 1;
        private const string CodeStart = "ODETPLAN";
        // These come from other people, so nothing in them can be trusted
        private const int MaxBuilds = 500;
        private const int MaxBodies = 1000;
        private const int MaxSlots = 99;
        /// <summary>In a system. Far more than any has, but not so many that they take forever to draw.</summary>
        private const int MaxTotalSlots = 2000;
        private const int MaxNameLength = 80;

        /// <summary>Browsers on Windows don't open app links much longer than this, and it has to fit in a chat message too.</summary>
        private const int MaxLinkData = 1900;

        private const string Damaged = "Part of that plan is missing or has changed. Copy all of it, then try again.";
        private const string Newer = "That plan is from a newer version of Elite Tracker. Update it, then try again.";
        private const string HowTo = "There is no colony plan there. Copy a share code or link, then try again.";

        #region Format
        private sealed class SharedPlan
        {
            [JsonProperty("format")] public string? Format { get; set; }
            [JsonProperty("version")] public int Version { get; set; }
            [JsonProperty("system")] public string? System { get; set; }
            /// <summary>The game's SystemAddress, which others call the id64.</summary>
            [JsonProperty("address")] public ulong Address { get; set; }
            [JsonProperty("builds")] public List<SharedBuild?>? Builds { get; set; }
            /// <summary>By the game's BodyID.</summary>
            [JsonProperty("orbitalSlots")] public Dictionary<int, int>? OrbitalSlots { get; set; }
            [JsonProperty("surfaceSlots")] public Dictionary<int, int>? SurfaceSlots { get; set; }
            /// <summary>Only for the web page, which doesn't have the list of systems with no slots.</summary>
            [JsonProperty("closed")] public bool IsClosed { get; set; }
            [JsonProperty("reserves")] public string? Reserves { get; set; }
            /// <summary>For those who can't get them from anywhere else. Left out of links that would be too long.</summary>
            [JsonProperty("bodies")] public List<SharedBody?>? Bodies { get; set; }
        }

        private sealed class SharedBuild
        {
            [JsonProperty("build")] public string? Build { get; set; }
            [JsonProperty("type")] public string? Type { get; set; }
            [JsonProperty("status")] public string? Status { get; set; }
            [JsonProperty("bodyId")] public int? BodyId { get; set; }
            [JsonProperty("body")] public string? Body { get; set; }
            [JsonProperty("name")] public string? Name { get; set; }
            [JsonProperty("guess")] public bool? IsGuess { get; set; }
        }
        #endregion

        #region Sharing
        /// <param name="bodies">Everything known in the system, for those who haven't scanned it.</param>
        public static string GetJson(ColonyPlan plan, IReadOnlyList<MapBody> bodies, ColonyReserves? reserves, bool indented = true)
        {
            return JsonConvert.SerializeObject(Create(plan, bodies, reserves, true, false), indented ? Formatting.Indented : Formatting.None, new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore, DefaultValueHandling = DefaultValueHandling.Ignore });
        }

        private static SharedPlan Create(ColonyPlan plan, IReadOnlyList<MapBody> bodies, ColonyReserves? reserves, bool withBodies, bool isSmall)
        {
            var bodyNames = bodies.ToDictionary(x => x.Id, x => GetBuildBodyName(x.Name));
            return new()
            {
                Format = Format,
                Version = Version,
                System = plan.SystemName,
                Address = plan.SystemAddress,
                Builds = [.. plan.Builds.Select(x => new SharedBuild
                {
                    Build = x.Build.ToString(),
                    Type = x.Type,
                    Status = x.Status.ToString(),
                    BodyId = x.BodyId,
                    Body = x.BodyId is { } id ? bodyNames.GetValueOrDefault(id) ?? x.BodyName : null,
                    Name = x.Name.Length == 0 ? null : x.Name,
                    IsGuess = x.IsGuess ? true : null,
                })],
                OrbitalSlots = plan.OrbitalSlots.Count == 0 ? null : plan.OrbitalSlots,
                SurfaceSlots = plan.SurfaceSlots.Count == 0 ? null : plan.SurfaceSlots,
                IsClosed = ClosedSystems.Contains(plan.SystemAddress),
                Reserves = withBodies ? reserves?.ToString() : null,
                Bodies = withBodies && bodies.Count > 0 ? [.. SharedBody.Create(bodies, isSmall)] : null,
            };
        }

        /// <summary>The main star has no name of its own.</summary>
        private static string GetBuildBodyName(string? name) => string.IsNullOrEmpty(name) ? "Star" : name;
        private static string GetBuildBodyName(SharedBody body) => GetBuildBodyName(body.Name);

        public static string GetCode(ColonyPlan plan, IReadOnlyList<MapBody> bodies, ColonyReserves? reserves)
        {
            // Not the base 64 for links, as chats use its underscores for italics
            return $"{CodeStart}{Version}-{Convert.ToBase64String(Pack(plan, bodies, reserves, true)).TrimEnd('=')};";
        }

        /// <summary>What our server keeps for a short link, which has room for everything.</summary>
        public static string GetData(ColonyPlan plan, IReadOnlyList<MapBody> bodies, ColonyReserves? reserves) => Base64Url.EncodeToString(Pack(plan, bodies, reserves, true));

        /// <param name="hasBodies">False if they had to be left out.</param>
        public static string GetLink(ColonyPlan plan, IReadOnlyList<MapBody> bodies, ColonyReserves? reserves, out bool hasBodies)
        {
            var data = Base64Url.EncodeToString(Pack(plan, bodies, reserves, true));
            if (data.Length > MaxLinkData)
                data = Base64Url.EncodeToString(Pack(plan, bodies, reserves, true, true));
            hasBodies = data.Length <= MaxLinkData;
            if (!hasBodies)
                data = Base64Url.EncodeToString(Pack(plan, bodies, reserves, false));
            return $"{PageUrl}#{data}";
        }

        private static byte[] Pack(ColonyPlan plan, IReadOnlyList<MapBody> bodies, ColonyReserves? reserves, bool withBodies, bool isSmall = false)
        {
            using var packed = new MemoryStream();
            using (var zlib = new ZLibStream(packed, CompressionLevel.SmallestSize, true))
                zlib.Write(Encoding.UTF8.GetBytes(Compact(Create(plan, bodies, reserves, withBodies, isSmall))));
            return packed.ToArray();
        }
        #endregion

        #region Reading
        [GeneratedRegex(@"ODETPLAN(\d{1,6})-([A-Za-z0-9+/\s]*)(;?)")]
        private static partial Regex CodeRegex();

        [GeneratedRegex(@"(?:github\.io/plan/?(?:index\.html)?#|odet:/*plan/?\?data=)([A-Za-z0-9_\-]*)", RegexOptions.IgnoreCase)]
        private static partial Regex LinkRegex();

        /// <summary>Whether a link that opened the app is for a plan.</summary>
        public static bool IsLink(string? text) => BuildLink.IsLink(text) && LinkRegex().IsMatch(text!);

        /// <summary>Reads a code or link, which can have other text around it, or what is in a file.</summary>
        /// <param name="leftOut">How many builds this version doesn't know.</param>
        /// <param name="error">What to tell the user when it can't be read.</param>
        /// <returns>Null if it can't be read.</returns>
        public static ColonyPlan? Read(string? text, out int leftOut, out string error)
        {
            leftOut = 0;
            error = HowTo;
            text = text?.Trim().TrimStart('\uFEFF');

            if (string.IsNullOrEmpty(text))
                return null;

            if (text[0] != '{')
            {
                byte[] packed;
                try
                {
                    if (CodeRegex().Match(text) is { Success: true } code)
                    {
                        error = Damaged;
                        if (int.Parse(code.Groups[1].Value) != Version)
                        {
                            error = Newer;
                            return null;
                        }
                        if (code.Groups[3].Length == 0)
                            return null;

                        // Emails and some chats split long lines
                        var data = string.Concat(code.Groups[2].Value.Where(x => !char.IsWhiteSpace(x)));
                        packed = Convert.FromBase64String(data.PadRight((data.Length + 3) / 4 * 4, '='));
                    }
                    else if (LinkRegex().Match(text) is { Success: true } link)
                    {
                        error = Damaged;
                        packed = Base64Url.DecodeFromChars(link.Groups[1].Value);
                    }
                    else
                        return null;

                    using var zlib = new ZLibStream(new MemoryStream(packed), CompressionMode.Decompress);
                    if (ShareCode.Read(zlib) is not { } unpacked)
                        return null;
                    text = new UTF8Encoding(false, true).GetString(unpacked);
                    // The first ones had the JSON in them
                    if (!text.StartsWith('{'))
                        return Read(Expand(text), ref leftOut, ref error);
                }
                catch (Exception e) when (e is FormatException or OverflowException or InvalidDataException or ArgumentException)
                {
                    return null;
                }
            }

            try
            {
                return JsonConvert.DeserializeObject<SharedPlan>(text) is { } shared ? Read(shared, ref leftOut, ref error) : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static ColonyPlan? Read(SharedPlan shared, ref int leftOut, ref string error)
        {
            if (shared.Format != Format)
                return null;

            if (shared.Version != Version)
            {
                error = shared.Version > Version ? Newer : Damaged;
                return null;
            }

            var plan = new ColonyPlan { SystemAddress = shared.Address, SystemName = Clean(shared.System) };
            if (plan.SystemAddress == 0 || plan.SystemName.Length == 0 || shared.Builds?.Count > MaxBuilds)
            {
                error = Damaged;
                return null;
            }

            foreach (var build in shared.Builds ?? [])
            {
                if (build is null
                    || !Enum.TryParse<ColonisationBuild>(build.Build, out var kind)
                    || ColonyAssetCatalogue.Find(kind, build.Type) is not { } info)
                {
                    leftOut++;
                    continue;
                }

                plan.Builds.Add(new()
                {
                    Build = info.Build,
                    Type = info.Name,
                    Status = Enum.TryParse<ColonyBuildStatus>(build.Status, out var status) && Enum.IsDefined(status) ? status : ColonyBuildStatus.Planned,
                    BodyId = build.BodyId,
                    BodyName = build.BodyId is null ? null : Clean(build.Body) is { Length: > 0 } body ? body : null,
                    Name = Clean(build.Name),
                    IsGuess = build.IsGuess == true,
                });
            }

            plan.OrbitalSlots = ReadSlots(shared.OrbitalSlots);
            plan.SurfaceSlots = ReadSlots(shared.SurfaceSlots);
            plan.Bodies = [.. (shared.Bodies ?? []).Take(MaxBodies).OfType<SharedBody>().Where(x => x.Clean()).DistinctBy(x => x.Id)];
            plan.Reserves = Enum.TryParse<ColonyReserves>(shared.Reserves, out var reserves) && Enum.IsDefined(reserves) ? reserves : null;
            plan.SortByStarted();

            if (plan.IsEmpty)
            {
                error = leftOut > 0 ? Newer : "That plan has nothing in it.";
                return null;
            }

            error = string.Empty;
            return plan;
        }

        private static Dictionary<int, int> ReadSlots(Dictionary<int, int>? slots)
        {
            var ret = slots?.Where(x => x.Value is >= 0 and <= MaxSlots).Take(MaxBuilds).ToDictionary() ?? [];
            return ret.Values.Sum() > MaxTotalSlots ? [] : ret;
        }

        /// <summary>Keeps text from someone else to one short line.</summary>
        internal static string Clean(string? text, int maxLength = MaxNameLength)
        {
            text = string.Concat((text ?? string.Empty).Where(x => !char.IsControl(x))).Trim();
            return text.Length > maxLength ? text[..maxLength].TrimEnd() : text;
        }
        #endregion
    }
}
