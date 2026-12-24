using EliteJournalReader;
using Newtonsoft.Json.Linq;

namespace ODEliteTracker.Services.CommanderLogs
{
    /// <summary>What was scanned this session and is still to be sold. Events have to be added in the order they happened. Not thread safe.</summary>
    public sealed class UnsoldData
    {
        // Works out the values the same way as the exploration statistics
        private ExplorationStatisticsBuilder found = new();
        /// <summary>What each body was worth when it was sold, as it can be mapped afterwards.</summary>
        private readonly Dictionary<(ulong Address, int BodyId), long> sold = [];
        private readonly HashSet<(ulong Address, int BodyId, string Species)> samples = [];

        public void AddScan(JournalTypeEnum type, string json) => found.Add(ExplorationStatisticsBuilder.Read(type, json));

        public void AddSample(JObject evt, string json)
        {
            AddScan(JournalTypeEnum.ScanOrganic, json);
            samples.Add(((ulong?)evt["SystemAddress"] ?? 0, (int?)evt["Body"] ?? 0, (string?)evt["Species"] ?? string.Empty));
        }

        /// <param name="evt">Either of the events for selling exploration data.</param>
        public void SellSystems(JObject evt)
        {
            var systems = (evt["Systems"] as JArray ?? []).Select(x => (string?)x)
                .Concat((evt["Discovered"] as JArray ?? []).OfType<JObject>().Select(x => (string?)x["SystemName"]))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var body in found.GetBodyValues().Where(x => systems.Contains(x.SystemName)))
                sold[(body.Address, body.BodyId)] = body.Value;
        }

        public void SellSamples(JObject evt)
        {
            // The sale doesn't say where they were from
            foreach (var species in (evt["BioData"] as JArray ?? []).Select(x => (string?)x["Species"]))
            {
                var sample = samples.FirstOrDefault(x => x.Species == species);
                if (sample.Species is not null)
                    samples.Remove(sample);
            }
        }

        /// <summary>Dying loses the samples, and what was scanned if the ship was lost too.</summary>
        public void Lose(bool onFoot)
        {
            samples.Clear();
            if (onFoot)
                return;
            sold.Clear();
            found = new();
        }

        public long GetExplorationValue() => found.GetBodyValues().Sum(x => Math.Max(0, x.Value - sold.GetValueOrDefault((x.Address, x.BodyId))));

        public long GetOrganicValue() => found.GetOrganicValues().Where(x => samples.Contains((x.Address, x.BodyId, x.Species))).Sum(x => x.Value);
    }
}
