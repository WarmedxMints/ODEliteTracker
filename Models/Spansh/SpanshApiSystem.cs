using Newtonsoft.Json;

namespace ODEliteTracker.Models.Spansh
{

    public sealed record SpanshApiSystem
    {
        [JsonProperty("record")]
        public required SpanshStarSystem System { get; set; }
    }

    public class SpanshStarSystem
    {
        [JsonProperty("allegiance")]
        public string? Allegiance { get; set; }
        [JsonProperty("bodies")]
        public IReadOnlyList<SpanshApiBody> Bodies { get; set; } = [];
        [JsonProperty("body_count")]
        public int BodyCount { get; set; }
        [JsonProperty("controlling_minor_faction")]
        public string? ControllingMinorFaction { get; set; }
        [JsonProperty("controlling_minor_faction_state")]
        public string? ControllingMinorFactionState { get; set; }
        [JsonProperty("estimated_mapping_value")]
        public int EstimatedMappingValue { get; set; }
        [JsonProperty("estimated_scan_value")]
        public int EstimatedScanValue { get; set; }
        [JsonProperty("government")]
        public string? Government { get; set; }
        [JsonProperty("id64")]
        public ulong Id64 { get; set; }
        [JsonProperty("is_being_colonised")]
        public bool IsBeingColonised { get; set; }
        [JsonProperty("is_colonised")]
        public bool IsColonised { get; set; }
        [JsonProperty("known_permit")]
        public bool KnownPermit { get; set; }
        [JsonProperty("landmark_value")]
        public uint LandmarkValue { get; set; }
        [JsonProperty("minor_faction_presences")]
        public IReadOnlyList<SpanshFaction>? MinorFactionPresences { get; set; }
        [JsonProperty("name")]
        public required string Name { get; set; }
        [JsonProperty("needs_permit")]
        public bool NeedsPermit { get; set; }
        [JsonProperty("population")]
        public ulong Population { get; set; }
        [JsonProperty("primaryEconomy")]
        public string? PrimaryEconomy { get; set; }
        [JsonProperty("region")]
        public string? Region { get; set; }
        [JsonProperty("secondaryEconomy")]
        public string? SecondaryEconomy { get; set; }
        [JsonProperty("security")]
        public string? Security { get; set; }
        [JsonProperty("stations")]
        public IReadOnlyList<Station> Stations { get; set; } = [];
        [JsonProperty("synthesis_recipes")]
        public IReadOnlyList<Synthesis_Recipes> SynthesisRecipes { get; set; } = [];
        [JsonProperty("thargoid_war_failure_state")]
        public string? ThargoidWarFailureState { get; set; }
        [JsonProperty("thargoid_war_state")]
        public string? ThargoidWarState { get; set; }
        [JsonProperty("thargoid_war_success_state")]
        public string? ThargoidWarSuccessState { get; set; }
        [JsonProperty("updated_at")]
        public DateTime UpdatedAt { get; set; }
        [JsonProperty("x")]
        public double X { get; set; }
        [JsonProperty("y")]
        public double Y { get; set; }
        [JsonProperty("z")]
        public double Z { get; set; }
    }

    public class SpanshApiBody
    {
        [JsonProperty("distance_to_arrival")]
        public double DistanceToArrival { get; set; }
        [JsonProperty("estimated_mapping_value")]
        public ulong EstimatedMappingValue { get; set; }
        [JsonProperty("estimated_scan_value")]
        public ulong EstimatedScanValue { get; set; }
        [JsonProperty("id")]
        public ulong Id { get; set; }

        [JsonProperty("id64")]
        public ulong Id64 { get; set; }
        [JsonIgnore]
        public int EliteBodyId => (int)((Id64 >> 55) & 0x1FF);
        [JsonProperty("is_main_star", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsMainStar { get; set; }
        [JsonProperty("name")]
        public required string Name { get; set; }
        [JsonProperty("subType", NullValueHandling = NullValueHandling.Ignore)]
        public string? SubType { get; set; }
        [JsonProperty("type")]
        public string Type { get; set; } = string.Empty;
        [JsonProperty("terraforming_state", NullValueHandling = NullValueHandling.Ignore)]
        public string? TerraformingState { get; set; }
    }

    public class Station
    {
        [JsonProperty("controlling_minor_faction")]
        public string? ControllingFaction { get; set; }

        [JsonProperty("distance_to_arrival", NullValueHandling = NullValueHandling.Ignore)]
        public double? DistanceToArrival { get; set; }
        [JsonProperty("has_large_pad")]
        public bool HasLargePad { get; set; }
        [JsonProperty("has_market")]
        public bool HasMarket { get; set; }
        [JsonProperty("has_shipyard")]
        public bool HasShipyard { get; set; }
        [JsonProperty("large_pads")]
        public int LargePads { get; set; }
        [JsonProperty("market_id")]
        public ulong MarketId { get; set; }
        [JsonProperty("medium_pads")]
        public int MediumPads { get; set; }
        [JsonProperty("name")]
        public string? Name { get; set; }
        [JsonProperty("services")]
        public IReadOnlyList<string>? Services { get; set; }
        [JsonProperty("small_pads")]
        public int SmallPads { get; set; }
        [JsonProperty("type")]
        public string? Type { get; set; }
        [JsonProperty("has_outfitting")]
        public bool HasOutfitting { get; set; }
    }

    public class Synthesis_Recipes
    {
        [JsonProperty("level")]
        public required string Level { get; set; }
        [JsonProperty("name")]
        public required string Name { get; set; }
    }
}