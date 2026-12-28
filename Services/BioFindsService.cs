using Newtonsoft.Json;
using ODEliteTracker.Models.Galaxy;
using System.Net;
using System.Net.Http;

namespace ODEliteTracker.Services
{
    /// <param name="Finds">Of the whole species</param>
    /// <param name="Systems">How many have it</param>
    public sealed record NearestBioFinds(int Finds, int Systems, IReadOnlyList<BioFindSystem> Nearest);

    public sealed record BioFindSystem(string System, ulong Address, double X, double Y, double Z, double Distance, IReadOnlyList<BioFind> Finds);

    /// <param name="Body">Without the system's name, unless it has a name of its own. Null if it isn't known</param>
    /// <param name="Colour">The part of the variant's codex name, such as m. Null if it isn't known</param>
    public sealed record BioFind(string? Body, string? Colour);

    /// <param name="SquareSize">In light years</param>
    /// <param name="Squares">Three numbers for each: across, up, and how many systems. The first two are of the corner with the lowest x and z</param>
    public sealed record BioFindsMap(int SquareSize, IReadOnlyList<int> Squares);

    /// <summary>
    /// Where players have found each species, from our own server.
    /// Only the species and a position are sent to it.
    /// </summary>
    public sealed class BioFindsService(IHttpClientFactory clientFactory)
    {
        public const string ClientName = "BioFinds";

        private const string codexStart = "$Codex_Ent_";
        private const string codexEnd = "_Name;";
        private const int mapsToKeep = 12;
        /// <summary>The server makes them once a day</summary>
        private static readonly TimeSpan mapAge = TimeSpan.FromHours(12);

        private readonly HttpClient client = clientFactory.CreateClient(ClientName);
        private readonly Lock mapLock = new();
        private readonly Dictionary<string, (BioFindsMap? Map, DateTime ReadAt)> maps = [];

        /// <summary>The server's name for a species, such as stratum_07</summary>
        public static string GetName(string codex)
        {
            if (codex.StartsWith(codexStart, StringComparison.OrdinalIgnoreCase))
                codex = codex[codexStart.Length..];
            if (codex.EndsWith(codexEnd, StringComparison.OrdinalIgnoreCase))
                codex = codex[..^codexEnd.Length];
            return codex.ToLowerInvariant();
        }

        /// <summary>The server's name for a variant's colour, such as m</summary>
        public static string GetColour(string speciesCodex, string variantCodex)
        {
            var species = GetName(speciesCodex);
            var variant = GetName(variantCodex);
            return variant.StartsWith($"{species}_", StringComparison.Ordinal) ? variant[(species.Length + 1)..] : variant;
        }

        /// <returns>Null if nobody has found it</returns>
        /// <exception cref="HttpRequestException">It can't be reached</exception>
        public Task<NearestBioFinds?> GetNearestAsync(string speciesCodex, Position from, int count, CancellationToken token)
            => GetAsync<NearestBioFinds>(FormattableString.Invariant($"v1/species/{Uri.EscapeDataString(GetName(speciesCodex))}/nearest?x={from.X:0.#####}&y={from.Y:0.#####}&z={from.Z:0.#####}&count={count}"), token);

        /// <returns>Null if nobody has found it</returns>
        /// <exception cref="HttpRequestException">It can't be reached</exception>
        public async Task<BioFindsMap?> GetMapAsync(string speciesCodex, CancellationToken token)
        {
            var name = GetName(speciesCodex);

            lock (mapLock)
            {
                if (maps.TryGetValue(name, out var kept) && DateTime.UtcNow - kept.ReadAt < mapAge)
                    return kept.Map;
            }

            var map = await GetAsync<BioFindsMap>($"v1/species/{Uri.EscapeDataString(name)}/map", token).ConfigureAwait(false);

            lock (mapLock)
            {
                maps[name] = (map, DateTime.UtcNow);
                if (maps.Count > mapsToKeep)
                    maps.Remove(maps.MinBy(x => x.Value.ReadAt).Key);
            }
            return map;
        }

        private async Task<T?> GetAsync<T>(string address, CancellationToken token) where T : class
        {
            using var response = await client.GetAsync(address, token).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound)
                return null;

            response.EnsureSuccessStatusCode();
            var text = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
            return JsonConvert.DeserializeObject<T>(text) ?? throw new JsonSerializationException("The reply was empty");
        }
    }
}
