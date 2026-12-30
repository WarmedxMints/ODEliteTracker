using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Spansh;
using ODMVVM.Events;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Web;

namespace ODEliteTracker.Services
{
    public sealed class SpanshSystemSearchResponse
    {
        [JsonProperty("count")]
        public int Count { get; set; }

        [JsonProperty("results")]
        public List<SpanshSystemSearchResult> Results { get; set; } = [];
    }

    public sealed class SpanshSystemSearchStation
    {
        [JsonProperty("controlling_minor_faction")]
        public string? ControllingFaction { get; set; }

        [JsonProperty("services")]
        public List<string>? Services { get; set; }

        public bool SellsClaims => Services?.Contains("System Colonisation") == true;
    }

    public sealed class SpanshSystemSearchResult
    {
        [JsonProperty("id64")]
        public ulong Id64 { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; } = string.Empty;

        [JsonProperty("x")]
        public double X { get; set; }

        [JsonProperty("y")]
        public double Y { get; set; }

        [JsonProperty("z")]
        public double Z { get; set; }

        [JsonProperty("is_colonised")]
        public bool? IsColonised { get; set; }

        [JsonProperty("is_being_colonised")]
        public bool? IsBeingColonised { get; set; }

        [JsonProperty("population")]
        public long? Population { get; set; }

        [JsonProperty("controlling_minor_faction")]
        public string? ControllingFaction { get; set; }

        [JsonProperty("stations")]
        public List<SpanshSystemSearchStation>? Stations { get; set; }

        // The boxel map saves these, and has no use for the rest
        public bool ShouldSerializeIsColonised() => false;
        public bool ShouldSerializeIsBeingColonised() => false;
        public bool ShouldSerializePopulation() => false;
        public bool ShouldSerializeControllingFaction() => false;
        public bool ShouldSerializeStations() => false;

        //[JsonProperty("estimated_mapping_value")]
        //public int EstimatedMappingValue { get; set; }

        //[JsonProperty("estimated_scan_value")]
        //public int EstimatedScanValue { get; set; }

        //[JsonProperty("bodies")]
        //public IReadOnlyList<SpanshApiBody> Bodies { get; set; } = [];
    }

    public sealed class SpanshClient(HttpClient httpClient)
    {
        private readonly HttpClient spanshClient = httpClient;
        // args for exo route ?avoid_thargoids=1&from=Sol&loop=1&max_distance=50000&max_results=100&min_value=10000000&radius=150&range=70&use_mapping_value=1
        //r2r & world type
        private const string RICHES_ROUTE = "riches/route";
        private const string FLEETCARRIER_ROUTE = "fleetcarrier/route";
        private const string ROUTE = "route";
        private const string GALAXY_ROUTE = "generic/route";
        private const string TOURIST_ROUTE = "tourist/route";
        private const string EXOBIOLOGY_ROUTE = "exobiology/route";
        private const string COLONISATION_ROUTE = "colonisation/route";
        private const string TRADE_ROUTE = "trade/route";
        private const string RESULTS = "results/"; // job guid after.  Returns the status of the job and the results if completed
        private const string SYSTEMS = "systems";
        private const string STATIONS_NAME = "stations";
        private const string STATIONS_SEARCH = "stations/search";
        private const string SYSTEM = "system/";
        private const string SYSTEMS_SEARCH = "systems/search";
        private const string SEARCH_SYSTEMS = "search/systems"; // / system name as parameter.  Returns a list of systems containing the string
        private const string DUMP = "dump/"; // /systemaddress after.  Returns the spansh dump of the given id64 if it exists in spansh databse

        internal ODEventHandler<HttpErrorRespone> OnError = new();

        private readonly JsonSerializer ignoreNull = new()
        {
            NullValueHandling = NullValueHandling.Ignore,
        };

        public async Task<SpanshSystemSearchResult?> FindSystemByNameOrPrefixAsync(string queryText, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(queryText))
                return null;

            string trimmed = queryText.Trim();
            // If the user typed a boxel prefix like "Blae Eaec NW-V d2", append "*" for wildcard lookup
            string searchValue = trimmed.EndsWith('*') ? trimmed : $"{trimmed}*";

            try
            {
                var payload = new
                {
                    filters = new
                    {
                        name = new { value = searchValue }
                    },
                    sort = new[]
                    {
                new { id64 = new { direction = "asc" } }
                },
                    size = 1,
                    page = 0
                };

                string requestJson = JsonConvert.SerializeObject(payload);
                using var content = new StringContent(requestJson, Encoding.UTF8, "application/json");
                using var response = await spanshClient.PostAsync(SYSTEMS_SEARCH, content, cancellationToken);
                response.EnsureSuccessStatusCode();

                string responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
                var searchResponse = JsonConvert.DeserializeObject<SpanshSystemSearchResponse>(responseJson);

                return searchResponse?.Results.FirstOrDefault();
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (HttpRequestException httpException)
            {
                if (httpException.StatusCode != HttpStatusCode.NotFound)
                    OnError?.Invoke(this, HttpErrorHelpers.GetErrorMessage(httpException, "https://spansh.co.uk"));
                return null;
            }
        }

        public async Task<List<SpanshSystemSearchResult>> GetSystemsInBoxelAsync(Models.Galaxy.Position minCorner, Models.Galaxy.Position maxCorner, CancellationToken cancellationToken = default)
        {
            List<SpanshSystemSearchResult> allResults = [];
            const int pageSize = 500;
            int page = 0;

            try
            {
                while (true)
                {
                    var payload = new
                    {
                        filters = new
                        {
                            x = new { value = new[] { minCorner.X, maxCorner.X }, comparison = "<=>" },
                            y = new { value = new[] { minCorner.Y, maxCorner.Y }, comparison = "<=>" },
                            z = new { value = new[] { minCorner.Z, maxCorner.Z }, comparison = "<=>" }
                        },
                        sort = new[]
                        {
                        new { id64 = new { direction = "asc" } }
                    },
                        size = pageSize,
                        page
                    };

                    string requestJson = JsonConvert.SerializeObject(payload);
                    using var content = new StringContent(requestJson, Encoding.UTF8, "application/json");
                    using var response = await spanshClient.PostAsync(SYSTEMS_SEARCH, content, cancellationToken);
                    response.EnsureSuccessStatusCode();

                    string responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
                    var searchResponse = JsonConvert.DeserializeObject<SpanshSystemSearchResponse>(responseJson);

                    if (searchResponse?.Results is not { Count: > 0 })
                        break;

                    allResults.AddRange(searchResponse.Results);

                    if (allResults.Count >= searchResponse.Count || searchResponse.Results.Count < pageSize)
                        break;

                    page++;
                }
            }
            catch (OperationCanceledException)
            {
                // Ignore cancellation when player jumps to a new boxel mid-request
            }
            catch (HttpRequestException httpException)
            {
                if (httpException.StatusCode != HttpStatusCode.NotFound)
                    OnError?.Invoke(this, HttpErrorHelpers.GetErrorMessage(httpException, "https://spansh.co.uk"));
            }

            return allResults;
        }

        private static readonly string[] fixedStations =
        [
            "Asteroid base", "Coriolis Starport", "Dockable Planet Station", "Dodec Starport", "Mega ship", "Ocellus Starport",
            "Orbis Starport", "Outpost", "Planetary Outpost", "Planetary Port", "Settlement", "Surface Settlement"
        ];

        /// <summary>The nearest stations to a position with some of a commodity to sell, without fleet carriers. Null if Spansh couldn't be asked.</summary>
        /// <param name="commodity">The English name.</param>
        public Task<IReadOnlyList<SpanshSeller>?> GetSellers(string commodity, Models.Galaxy.Position around, int count, CancellationToken cancellationToken = default) =>
            FindSellers(new { market = GetInStock(commodity), type = new { value = fixedStations } }, around, count, cancellationToken);

        /// <summary>The nearest fleet carriers to a position seen selling a commodity lately. Null if Spansh couldn't be asked.</summary>
        /// <param name="commodity">The English name.</param>
        /// <param name="range">In light years.</param>
        public Task<IReadOnlyList<SpanshSeller>?> GetCarrierSellers(string commodity, Models.Galaxy.Position around, int range, int days, int count, CancellationToken cancellationToken = default) =>
            FindSellers(new
            {
                market = GetInStock(commodity),
                type = new { value = new[] { SpanshSeller.CarrierType } },
                market_updated_at = new { value = new[] { GetDay(-days), GetDay(1) }, comparison = "<=>" },
                distance = new { min = 0, max = range }
            }, around, count, cancellationToken);

        /// <summary>The stations in some systems that pay the most for a commodity. Null if Spansh couldn't be asked.</summary>
        public Task<IReadOnlyList<SpanshSeller>?> GetBuyers(BuyerSearch search, IReadOnlyCollection<string> systems, int count, CancellationToken cancellationToken = default)
        {
            var filters = GetFilters(search);
            filters["system_name"] = new { value = systems };

            return SearchStations(new { filters, sort = GetPriceSort(search), size = count, page = 0 }, cancellationToken);
        }

        /// <summary>The stations around a position that pay the most for a commodity. Null if Spansh couldn't be asked.</summary>
        /// <param name="range">In light years.</param>
        public Task<IReadOnlyList<SpanshSeller>?> GetBestBuyers(BuyerSearch search, Models.Galaxy.Position around, double range, int count, CancellationToken cancellationToken = default)
        {
            var filters = GetFilters(search);
            filters["distance"] = new { min = 0, max = range };

            return SearchStations(new
            {
                filters,
                sort = GetPriceSort(search),
                size = count,
                page = 0,
                reference_coords = new { x = around.X, y = around.Y, z = around.Z }
            }, cancellationToken);
        }

        /// <summary>The nearest stations to a position that buy a commodity. Null if Spansh couldn't be asked.</summary>
        public Task<IReadOnlyList<SpanshSeller>?> GetNearestBuyers(BuyerSearch search, Models.Galaxy.Position around, int count, CancellationToken cancellationToken = default) =>
            FindSellers(GetFilters(search), around, count, cancellationToken);

        private static Dictionary<string, object> GetFilters(BuyerSearch search)
        {
            var filters = new Dictionary<string, object>
            {
                ["market"] = new[] { new { name = search.Commodity, demand = new { value = new[] { Math.Max(1, search.MinDemand), 1_000_000_000 }, comparison = "<=>" } } },
                ["type"] = new { value = search.Carriers ? [SpanshSeller.CarrierType] : fixedStations },
                ["market_updated_at"] = new { value = new[] { GetDay(-search.Days), GetDay(1) }, comparison = "<=>" }
            };

            if (search.LargePad)
                filters["has_large_pad"] = new { value = true };
            return filters;
        }

        private static object GetPriceSort(BuyerSearch search) =>
            new[] { new { market_sell_price = new[] { new { name = search.Commodity, direction = "desc" } } } };

        private static string GetDay(int fromToday) => DateTime.UtcNow.AddDays(fromToday).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static object GetInStock(string commodity) =>
            new[] { new { name = commodity, supply = new { value = new[] { 1, 1_000_000_000 }, comparison = "<=>" } } };

        private Task<IReadOnlyList<SpanshSeller>?> FindSellers(object filters, Models.Galaxy.Position around, int count, CancellationToken cancellationToken) =>
            SearchStations(new
            {
                filters,
                sort = new[] { new { distance = new { direction = "asc" } } },
                size = count,
                page = 0,
                reference_coords = new { x = around.X, y = around.Y, z = around.Z }
            }, cancellationToken);

        private async Task<IReadOnlyList<SpanshSeller>?> SearchStations(object payload, CancellationToken cancellationToken)
        {
            try
            {
                using var content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");
                using var response = await spanshClient.PostAsync(STATIONS_SEARCH, content, cancellationToken);
                response.EnsureSuccessStatusCode();

                return JsonConvert.DeserializeObject<SpanshSellerSearchResponse>(await response.Content.ReadAsStringAsync(cancellationToken))?.Results;
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException)
            {
                return null;
            }
        }

        public async Task<SpanshSystemApiDump?> GetSystemDump(ulong address)
        {
            if (address == 0)
                return null;

            try
            {
                using var response = await spanshClient.GetAsync($"{DUMP}{address}");
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                var ret = JsonConvert.DeserializeObject<SpanshSystemApiDump>(json);
                return ret;
            }
            catch (HttpRequestException httpException)
            {
                if (httpException.StatusCode != HttpStatusCode.NotFound)
                    OnError?.Invoke(this, HttpErrorHelpers.GetErrorMessage(httpException, "http://spansh.co.uk"));
                return null;
            }
        }

        public async Task<SpanshApiSystem?> GetSpanshSystem(ulong address)
        {
            if (address == 0)
                return null;

            try
            {
                using var response = await spanshClient.GetAsync($"{SYSTEM}{address}");
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                var ret = JsonConvert.DeserializeObject<SpanshApiSystem>(json);
                return ret;
            }
            catch (HttpRequestException httpException)
            {
                if (httpException.StatusCode != HttpStatusCode.NotFound)
                    OnError?.Invoke(this, HttpErrorHelpers.GetErrorMessage(httpException, "http://spansh.co.uk"));
                return null;
            }
        }

        public async Task<bool> CheckSystemNameKnown(string name)
        {
            try
            {
                string query = $"{SEARCH_SYSTEMS}?q={HttpUtility.UrlEncode(name)}";

                using var response = await spanshClient.GetAsync(query);
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                var ret = JsonConvert.DeserializeObject<SpanshSystemNameSearchResponse>(json);
                if (ret == null)
                    return false;

                foreach (var item in ret.Results)
                {
                    if (string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }

                return false;
            }
            catch (HttpRequestException httpException)
            {
                if (httpException.StatusCode != HttpStatusCode.NotFound)
                    OnError?.Invoke(this, HttpErrorHelpers.GetErrorMessage(httpException, "http://spansh.co.uk"));
                return false;
            }
        }

        public async Task<SpanshSystemNameSearchResponse?> GetSystemNames(string name)
        {
            try
            {
                string query = $"{SEARCH_SYSTEMS}?q={HttpUtility.UrlEncode(name)}";

                using var response = await spanshClient.GetAsync(query);
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                var ret = JsonConvert.DeserializeObject<SpanshSystemNameSearchResponse>(json);
                if (ret == null)
                    return null;

                return ret;
            }
            catch (HttpRequestException httpException)
            {
                if (httpException.StatusCode != HttpStatusCode.NotFound)
                    OnError?.Invoke(this, HttpErrorHelpers.GetErrorMessage(httpException, "http://spansh.co.uk"));
                return null;
            }
        }

        public async Task<SpanshResponseBase?> GetApiRoute(SpanshApiParameters parameters, Action<string>? textUpdate)
        {
            try
            {
                var maxTime = 60;
                //We have a job id, check for updates
                if (!string.IsNullOrEmpty(parameters.JobId))
                {
                    var type = parameters.GetRouteType();
                    switch (type)
                    {
                        case SpanshRouteType.None:
                            return null;
                        case SpanshRouteType.GalaxyPlotter:
                        case SpanshRouteType.GalaxyPlotterOld:
                            if (parameters is ApiGalaxyRouteParameters galaxyParams)
                                maxTime = galaxyParams.MaxTime;
                            break;
                        default:
                            break;

                    }
                    return await GetResults(type, parameters.JobId, textUpdate);
                }

                SpanshApiParameters? @params = null;
                string html = string.Empty;
                switch (parameters.GetRouteType())
                {
                    case SpanshRouteType.RoadToRiches:
                        @params = parameters as ApiRoadToRichesParameters;
                        html = RICHES_ROUTE;
                        break;
                    case SpanshRouteType.NeutronRoute:
                        @params = parameters as ApiNeutronParameters;
                        html = ROUTE;
                        break;
                    case SpanshRouteType.Colonisation:
                        @params = parameters as ApiColonisationParameters;
                        html = COLONISATION_ROUTE;
                        break;
                    case SpanshRouteType.FleetCarrier:
                        @params = parameters as ApiFleetCarrierRouteParameters;
                        html = FLEETCARRIER_ROUTE;
                        break;
                    case SpanshRouteType.GalaxyPlotter:
                        if (parameters is ApiGalaxyRouteParameters gParams)
                        {
                            @params = gParams;
                            maxTime = gParams.MaxTime;
                            html = GALAXY_ROUTE;
                        }
                        break;
                    case SpanshRouteType.WorldTypeRoute:
                        @params = parameters as ApiWorldTypeParameters;
                        html = RICHES_ROUTE;
                        break;
                    case SpanshRouteType.Exobiology:
                        @params = parameters as ApiExobiologyRouteParameters;
                        html = EXOBIOLOGY_ROUTE;
                        break;
                    case SpanshRouteType.TouristRoute:
                        @params = parameters as ApiTouristRouteApiParameters;
                        html = TOURIST_ROUTE;
                        break;
                    case SpanshRouteType.TradePlanner:
                        @params = parameters as ApiTradePlannerParameters;
                        html = TRADE_ROUTE;
                        break;
                    default:
                        return null;
                }

                if (@params == null)
                    return null;

                var headers = JObject.FromObject(@params, ignoreNull)
                           .Properties()
                           .Select(ChechForArraysAndGetString)
                           .Where(x => !string.IsNullOrEmpty(x));

                var request = string.Join("&", headers);

                using var body = new StringContent(request, Encoding.UTF8, "application/x-www-form-urlencoded");
                await Task.Delay(500);

                textUpdate?.Invoke(Loc.Get("Contacting Spansh"));

                var ret = await spanshClient.PostAsync(html, body);

                if (ret.StatusCode != HttpStatusCode.Accepted)
                {
                    var json = await ret.Content.ReadAsStringAsync();
                    var jobject = JObject.Parse(json);
                    var error = jobject["error"]?.ToString();
                    switch (ret.StatusCode)
                    {
                        case HttpStatusCode.BadRequest:
                            if (!string.IsNullOrEmpty(error))
                            {
                                textUpdate?.Invoke(Loc.Format($"Spansh Returned Bad Request\nError : {error}"));
                                OnError?.Invoke(this, new HttpErrorRespone(HttpErrorResponeType.BadRequest, Loc.Format($"Bad Request\nStatus code : {ret.StatusCode}\n{ret.ReasonPhrase}")));
                                await Task.Delay(3000);
                                break;
                            }
                            textUpdate?.Invoke(Loc.Format($"Spansh Returned Bad Request\nStatus code : {ret.StatusCode}\n{ret.ReasonPhrase}"));
                            OnError?.Invoke(this, new HttpErrorRespone(HttpErrorResponeType.BadRequest, Loc.Format($"Bad Request\nStatus code : {ret.StatusCode}\n{ret.ReasonPhrase}")));
                            //Give the user a few seconds to read the message
                            await Task.Delay(3000);
                            break;
                        default:
                            textUpdate?.Invoke(Loc.Format($"Error Getting Route\nStatus code : {ret.StatusCode}\n{ret.ReasonPhrase}"));
                            OnError?.Invoke(this, new HttpErrorRespone(HttpErrorResponeType.Unknown, Loc.Format($"Error Getting Route\nStatus code : {ret.StatusCode}\n{ret.ReasonPhrase}")));

                            break;
                    }
                    return null;
                }

                var responseText = await ret.Content.ReadAsStringAsync();
                var response = JsonConvert.DeserializeObject<SpanshResponseBase>(responseText);

                if (response == null)
                    return null;

                var result = await GetResults(parameters.GetRouteType(), response.Job, textUpdate, maxTime);
                return result;
            }
            catch (Exception ex)
            {
                var error = HttpErrorHelpers.GetErrorMessage(ex, "http://spansh.co.uk");
                textUpdate?.Invoke(error.Message);
                OnError?.Invoke(this, error);
                return null;
            }
        }
        //Invariant Culture so we get decimal places instead of commas
        private static string ChechForArraysAndGetString(JProperty token)
        {
            if (token.Value.Type == JTokenType.Array)
            {
                List<string> ret = [];

                foreach (var value in token.Value)
                {
                    if (value is JObject obj && obj.TryGetValue("name", out var val))
                    {
                        ret.Add(string.Format(CultureInfo.InvariantCulture, "{0}={1}", token.Name, val));
                        continue;
                    }

                    ret.Add(string.Format(CultureInfo.InvariantCulture, "{0}={1}", token.Name, Uri.EscapeDataString(value.ToString())));
                }
                return string.Join("&", ret);
            }
            if (token.Value.Type == JTokenType.Boolean)
            {
                var b = token.Value.ToObject<bool>();
                var res = b ? "1" : "0";
                return $"{token.Name}={res}";
            }
            if (token.Value.Type == JTokenType.Object)
            {
                if (token.Value is JObject obj && obj.TryGetValue("name", out var val))
                {
                    return $"{token.Name}={val}";
                }
            }
            return string.Format(CultureInfo.InvariantCulture, "{0}={1}", token.Name, Uri.EscapeDataString(token.Value.ToString()));
        }

        private async Task<SpanshResponseBase?> GetResults(SpanshRouteType type, string job, Action<string>? textUpdate, int maxTimeSeconds = 60)
        {
            return type switch
            {
                SpanshRouteType.RoadToRiches => await GetResultsActual<ApiRoadToRichesRoute>(job, textUpdate, maxTimeSeconds),
                SpanshRouteType.NeutronRoute => await GetResultsActual<ApiNeutronRoute>(job, textUpdate, maxTimeSeconds),
                SpanshRouteType.Colonisation => await GetResultsActual<ApiColonisationRoute>(job, textUpdate, maxTimeSeconds),
                SpanshRouteType.FleetCarrier => await GetResultsActual<ApiFleetCarrierRoute>(job, textUpdate, maxTimeSeconds),
                SpanshRouteType.GalaxyPlotter => await GetResultsActual<ApiGalaxyPlotterRoute>(job, textUpdate, maxTimeSeconds),
                SpanshRouteType.WorldTypeRoute => await GetResultsActual<ApiWorldTypeRoute>(job, textUpdate, maxTimeSeconds),
                SpanshRouteType.Exobiology => await GetResultsActual<ApiExobiologyRoute>(job, textUpdate, maxTimeSeconds),
                SpanshRouteType.TouristRoute => await GetResultsActual<ApiTouristRoute>(job, textUpdate, maxTimeSeconds),
                SpanshRouteType.TradePlanner => await GetResultsActual<ApiTradePlannerRoute>(job, textUpdate, maxTimeSeconds),
                _ => null,
            };
        }
        private async Task<T?> GetResultsActual<T>(string job, Action<string>? textUpdate, int maxTimeSeconds = 60) where T : SpanshResponseBase
        {
            await Task.Delay(1000);
            textUpdate?.Invoke(Loc.Get("Waiting for Results"));
            await Task.Delay(9000);
            T? response = null;
            string json = string.Empty;
            try
            {
                JsonSerializerSettings ignoreNull = new()
                {
                    NullValueHandling = NullValueHandling.Ignore,
                    DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate,
                };

                var pollIntervalMs = 5000;
                var elasped = TimeSpan.Zero;
                var elaspedLimit = TimeSpan.FromSeconds(maxTimeSeconds);
                var startTime = DateTime.UtcNow;
                while (elasped < elaspedLimit)
                {
                    json = await spanshClient.GetStringAsync($"{RESULTS}{job}");
                    response = JsonConvert.DeserializeObject<T>(json, ignoreNull);

                    if (response != null && response.State == "completed" && response.Status == "ok")
                    {
                        textUpdate?.Invoke(Loc.Format($"State : {response.State}\nStatus : {response.Status}"));
                        await Task.Delay(1000);
                        return response;
                    }
                    if (response != null)
                        textUpdate?.Invoke(Loc.Format($"State : {response.State}\nStatus : {response.Status}"));
                    await Task.Delay(pollIntervalMs);
                    elasped = DateTime.UtcNow - startTime;
#if DEBUG
                    Debug.WriteLine($"Elased Time on Spansh Query {elasped.TotalSeconds}");
#endif
                }

                textUpdate?.Invoke(Loc.Get("Timed Out Getting Response"));
                await Task.Delay(5000);
                return response;
            }
            catch (HttpRequestException http)
            {
                if (http.StatusCode == HttpStatusCode.InternalServerError && response != null)
                {
                    textUpdate?.Invoke(Loc.Format($"Error Getting Route\nState : {response.State}\nStatus : {response.Status}"));
                    await Task.Delay(5000);
                }
                return response;
            }
            catch (Exception ex)
            {
                var error = HttpErrorHelpers.GetErrorMessage(ex, "http://spansh.co.uk");
                OnError?.Invoke(this, error);
                return response;
            }
        }


    }
}