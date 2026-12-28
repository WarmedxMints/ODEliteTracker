using Newtonsoft.Json;
using ODEliteTracker.Database;
using ODJournalDatabase.Database.Interfaces;
using ODMVVM.Models.Influence;
using System.Net;
using System.Net.Http;

namespace ODEliteTracker.Services
{
    /// <summary>
    /// How the influence of a system's factions has changed, from the journals of every commander and from our own server.
    /// Only the system's address is sent to it.
    /// </summary>
    public sealed class InfluenceHistoryService(IHttpClientFactory clientFactory, IODDatabaseProvider databaseProvider)
    {
        private const int systemsToKeep = 20;
        /// <summary>The server says that its answers are good for this long</summary>
        private static readonly TimeSpan keepFor = TimeSpan.FromMinutes(5);

        // The same server
        private readonly HttpClient client = clientFactory.CreateClient(BioFindsService.ClientName);
        private readonly ODEliteTrackerDatabaseProvider databaseProvider = (ODEliteTrackerDatabaseProvider)databaseProvider;
        private readonly Lock keptLock = new();
        private readonly Dictionary<ulong, (ServerFactions? Factions, DateTime ReadAt)> kept = [];

        public Task<List<FactionVisit>> GetVisitsAsync(ulong address, CancellationToken token)
            => Task.Run(() => databaseProvider.GetFactionVisits(address, token), token);

        /// <returns>Null if the server doesn't know the system</returns>
        /// <exception cref="HttpRequestException">It can't be reached</exception>
        public async Task<ServerFactions?> GetFactionsAsync(ulong address, CancellationToken token)
        {
            lock (keptLock)
            {
                if (kept.TryGetValue(address, out var known) && DateTime.UtcNow - known.ReadAt < keepFor)
                    return known.Factions;
            }

            using var response = await client.GetAsync($"v1/systems/{address}/factions", token).ConfigureAwait(false);
            ServerFactions? factions = null;

            if (response.StatusCode != HttpStatusCode.NotFound)
            {
                response.EnsureSuccessStatusCode();
                var text = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
                factions = JsonConvert.DeserializeObject<ServerFactions>(text, new JsonSerializerSettings { DateTimeZoneHandling = DateTimeZoneHandling.Utc });
                if (factions is not { Factions: { } list } || list.Any(x => x is not { Name: not null, History: { Count: > 0 } }))
                    throw new JsonSerializationException("The reply wasn't right");
            }

            lock (keptLock)
            {
                kept[address] = (factions, DateTime.UtcNow);
                if (kept.Count > systemsToKeep)
                    kept.Remove(kept.MinBy(x => x.Value.ReadAt).Key);
            }
            return factions;
        }
    }
}
