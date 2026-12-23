using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Spansh;
using System.Net.Http;
using Position = ODEliteTracker.Models.Galaxy.Position;

namespace ODEliteTracker.Services
{
    /// <summary>A system EDSM has the position of.</summary>
    /// <param name="StarClass">As the game writes it, or empty.</param>
    public sealed record EdsmSystem(ulong Id64, string Name, Position Position, string StarClass, string ControllingFaction, long Population);

    /// <param name="Total">From the discovery scan, or 0 when nobody has sent one.</param>
    /// <param name="Known">How many of them have been scanned.</param>
    public sealed record EdsmBodyCounts(int Total, int Known, int Stars);

    /// <summary>Looks systems up on EDSM, which needs no API key.</summary>
    public sealed class EdsmSystemSearch(IHttpClientFactory clientFactory)
    {
        private static readonly JsonSerializer bodySerializer = JsonSerializer.Create(new() { NullValueHandling = NullValueHandling.Ignore });

        /// <summary>The longest side EDSM allows.</summary>
        private const double MaxCube = 200;
        /// <summary>To keep the address a reasonable length.</summary>
        private const int MaxNames = 50;
        private const string Details = "&showId=1&showCoordinates=1&showInformation=1&showPrimaryStar=1";

        /// <summary>Everything in the smallest cube around both corners. Throws when EDSM can't be reached.</summary>
        public async Task<List<EdsmSystem>> GetSystemsAsync(Position min, Position max, CancellationToken token = default)
        {
            var size = Math.Min(MaxCube, Math.Max(max.X - min.X, Math.Max(max.Y - min.Y, max.Z - min.Z)));
            var reply = await GetAsync(FormattableString.Invariant($"api-v1/cube-systems?x={(min.X + max.X) / 2}&y={(min.Y + max.Y) / 2}&z={(min.Z + max.Z) / 2}&size={Math.Ceiling(size)}{Details}"), token);
            // It isn't a list when there is nothing there
            return reply is JArray list ? [.. list.Select(Read).OfType<EdsmSystem>()] : [];
        }

        public async Task<EdsmSystem?> GetSystemAsync(string name, CancellationToken token = default)
        {
            return Read(await GetAsync($"api-v1/system?systemName={Uri.EscapeDataString(name)}{Details}", token));
        }

        /// <summary>Only has those EDSM knows, so a whole route can be asked for.</summary>
        public async Task<List<EdsmSystem>> GetSystemsAsync(IEnumerable<string> names, CancellationToken token = default)
        {
            var ret = new List<EdsmSystem>();
            foreach (var some in names.Chunk(MaxNames))
            {
                var query = string.Join('&', some.Select(x => $"systemName[]={Uri.EscapeDataString(x)}"));
                if (await GetAsync($"api-v1/systems?{query}{Details}", token) is JArray list)
                    ret.AddRange(list.Select(Read).OfType<EdsmSystem>());
            }
            return ret;
        }

        /// <returns>Null when it has no bodies there.</returns>
        public async Task<EdsmBodyCounts?> GetBodyCountsAsync(ulong address, CancellationToken token = default)
        {
            if (await GetAsync($"api-system-v1/bodies?systemId64={address}", token) is not JObject system)
                return null;

            var bodies = system["bodies"] as JArray ?? [];
            var total = system.Value<int?>("bodyCount") ?? 0;
            return total == 0 && bodies.Count == 0 ? null : new(total, bodies.Count, bodies.Count(x => x.Value<string>("type") == "Star"));
        }

        /// <summary>The bodies in the same form as Spansh's. It has no barycentres, nor where along its orbit anything was.</summary>
        /// <returns>Null when it has none there.</returns>
        public async Task<SpanshSystem?> GetBodiesAsync(ulong address, CancellationToken token = default)
        {
            if (await GetAsync($"api-system-v1/bodies?systemId64={address}", token) is not JObject system || system["bodies"] is not JArray { Count: > 0 } list)
                return null;

            var bodies = list.Select(ReadBody).OfType<SpanshBody>().DistinctBy(x => x.BodyId).ToList();
            return bodies.Count == 0 ? null : new()
            {
                Id64 = address,
                Name = system.Value<string>("name") ?? string.Empty,
                BodyCount = system.Value<int?>("bodyCount") ?? 0,
                Bodies = bodies,
                HasPosition = false,
            };
        }

        /// <summary>
        /// EDSM says that many locked bodies aren't. They turn once an orbit, and any going backwards aren't locked.
        /// Of 222 bodies in 7 systems this gives 6 a different answer to Spansh.
        /// </summary>
        private static bool IsLocked(SpanshBody body)
        {
            return body.OrbitalPeriod > 0 && body.RotationalPeriod is > 0 and var rotation && Math.Abs((rotation / body.OrbitalPeriod) - 1) <= 0.05;
        }

        private static SpanshBody? ReadBody(JToken token)
        {
            // Some from before the journal had body IDs have never been scanned again
            if (token["bodyId"] is not { Type: JTokenType.Integer } || token["name"] is not { Type: JTokenType.String })
                return null;

            try
            {
                var body = token.ToObject<SpanshBody>(bodySerializer);
                if (body is null)
                    return null;

                body.IsFromEdsm = true;
                body.RotationalPeriodTidallyLocked = body.RotationalPeriodTidallyLocked == true || IsLocked(body);
                // Spansh has these in metres
                foreach (var ring in (body.Rings ?? []).Concat(body.Belts ?? []))
                {
                    ring.InnerRadius *= 1000;
                    ring.OuterRadius *= 1000;
                }
                return body;
            }
            catch (JsonException)
            {
                // Better to have the rest than nothing
                return null;
            }
        }

        private async Task<JToken> GetAsync(string url, CancellationToken token)
        {
            // Replies are cached for a day, even when there was nothing. An address EDSM hasn't seen gets a new one
            using var client = clientFactory.CreateClient("EDSM");
            using var response = await client.GetAsync($"{url}&t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}", token);
            response.EnsureSuccessStatusCode();
            return JToken.Parse(await response.Content.ReadAsStringAsync(token));
        }

        private static EdsmSystem? Read(JToken token)
        {
            if (token is not JObject system
                || system["id64"] is not { Type: JTokenType.Integer } id
                || system.Value<string>("name") is not { Length: > 0 } name
                || system["coords"] is not JObject coords)
                return null;

            // These are empty lists when there is nothing known
            var information = system["information"] as JObject;
            var star = (system["primaryStar"] as JObject)?.Value<string>("type");
            return new(id.Value<ulong>(),
                       name,
                       new(coords.Value<double>("x"), coords.Value<double>("y"), coords.Value<double>("z")),
                       GetStarClass(star),
                       information?.Value<string>("faction") ?? string.Empty,
                       information?.Value<long?>("population") ?? 0);
        }

        /// <summary>From its descriptions, such as "M (Red dwarf) Star" and "White Dwarf (DA) Star".</summary>
        internal static string GetStarClass(string? type)
        {
            if (string.IsNullOrEmpty(type))
                return string.Empty;
            if (type.StartsWith("White Dwarf"))
                return type.Split('(', ')') is { Length: > 1 } parts ? parts[1] : "D";
            if (type.StartsWith("Neutron"))
                return "N";
            if (type.Contains("Black Hole"))
                return "H";
            if (type.StartsWith("T Tauri"))
                return "TTS";
            if (type.StartsWith("Herbig"))
                return "AeBe";
            if (type.StartsWith("Wolf-Rayet"))
                return type.Split(' ') is { Length: > 2 } words ? words[1] : "W";
            var first = type.Split(' ', '-')[0];
            return first.Length <= 3 ? first : string.Empty;
        }
    }
}
