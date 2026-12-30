using ODEliteTracker.Database;
using ODJournalDatabase.Database.Interfaces;
using ODMVVM.Models.Influence;
using ODMVVM.Services.GalaxyApi;

namespace ODEliteTracker.Services
{
    /// <summary>
    /// How the influence of a system's factions has changed, from the journals of every commander and from our own server.
    /// Only the system's address is sent to it.
    /// </summary>
    public sealed class InfluenceHistoryService(GalaxyApiClient client, IODDatabaseProvider databaseProvider)
    {
        private readonly ODEliteTrackerDatabaseProvider databaseProvider = (ODEliteTrackerDatabaseProvider)databaseProvider;

        public Task<List<FactionVisit>> GetVisitsAsync(ulong address, CancellationToken token)
            => Task.Run(() => databaseProvider.GetFactionVisits(address, token), token);

        /// <returns>Null if the server doesn't know the system</returns>
        /// <exception cref="System.Net.Http.HttpRequestException">It can't be reached</exception>
        public Task<ServerFactions?> GetFactionsAsync(ulong address, CancellationToken token) => client.GetFactionsAsync(address, token);
    }
}
