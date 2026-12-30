using Newtonsoft.Json;

namespace ODEliteTracker.Models.Spansh
{
    public sealed record SpanshSellerSearchResponse([property: JsonProperty("results")] List<SpanshSeller>? Results);

    /// <summary>A station from a search, with only what we use.</summary>
    /// <param name="DockingAccess">Who can dock at a fleet carrier. Null for a station, or if it isn't known.</param>
    public sealed record SpanshSeller([property: JsonProperty("system_name")] string SystemName,
                                       [property: JsonProperty("name")] string Name,
                                       [property: JsonProperty("system_x")] double X,
                                       [property: JsonProperty("system_y")] double Y,
                                       [property: JsonProperty("system_z")] double Z,
                                       [property: JsonProperty("distance_to_arrival")] double Arrival,
                                       [property: JsonProperty("has_large_pad")] bool HasLargePad,
                                       [property: JsonProperty("carrier_docking_access")] string? DockingAccess,
                                       [property: JsonProperty("market_updated_at")] DateTime? MarketUpdated,
                                       [property: JsonProperty("type")] string? Type,
                                       [property: JsonProperty("market")] List<SpanshMarketItem>? Market)
    {
        public const string CarrierType = "Drake-Class Carrier";

        [JsonIgnore]
        public bool IsCarrier => Type == CarrierType;
    }

    /// <summary>What a station has to be like to sell something to it.</summary>
    /// <param name="Commodity">The English name.</param>
    /// <param name="Carriers">Only fleet carriers, otherwise only stations.</param>
    /// <param name="Days">How old the prices can be.</param>
    public sealed record BuyerSearch(string Commodity, int MinDemand, bool LargePad, bool Carriers, int Days);

    public sealed record SpanshMarketItem([property: JsonProperty("commodity")] string Commodity,
                                          [property: JsonProperty("supply")] long Supply,
                                          [property: JsonProperty("buy_price")] long BuyPrice,
                                          [property: JsonProperty("demand")] long Demand,
                                          [property: JsonProperty("sell_price")] long SellPrice);
}
