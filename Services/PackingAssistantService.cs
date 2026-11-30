using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TourwebsiteFYP.Services
{
    /*
    =========================================================
    NEW NEXVOY PACKING ASSISTANT API

    POST {AI:PackAssistantApiUrl}/pack
    Header: X-API-Key

    Request:
    {
        destination: {...},
        trip: {...},
        planner: {...},
        options: {...}
    }

    Response (documented shape - an OBJECT):
    {
        destination, trip, weather, model_inputs_used,
        ml_items, essentials, extra_weather_suggestions,
        groups, counts, notes, limitations, model
    }

    This service NEVER accepts an array body as a valid response.
    =========================================================
    */

    public class PackingRequest
    {
        [JsonProperty("destination")]
        public string Destination { get; set; }

        [JsonProperty("days")]
        public int Days { get; set; }

        [JsonProperty("startDate")]
        public string StartDate { get; set; }

        [JsonProperty("endDate")]
        public string EndDate { get; set; }

        [JsonProperty("tripType")]
        public string TripType { get; set; }

        [JsonProperty("travelers")]
        public List<TravelerGroup> Travelers { get; set; }

        [JsonProperty("weather")]
        public string Weather { get; set; }

        [JsonProperty("specialNeeds")]
        public string SpecialNeeds { get; set; }
    }

    public class TravelerGroup
    {
        [JsonProperty("ageGroup")]
        public string AgeGroup { get; set; }

        [JsonProperty("count")]
        public int Count { get; set; }
    }

    public class PackingResponse
    {
        [JsonProperty("weatherTip")]
        public string WeatherTip { get; set; }

        [JsonProperty("generalTips")]
        public List<string> GeneralTips { get; set; }

        [JsonProperty("categories")]
        public List<PackingCategory> Categories { get; set; }
    }

    public class PackingCategory
    {
        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("items")]
        public List<PackingItem> Items { get; set; }
    }

    public class PackingItem
    {
        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("quantity")]
        public string Quantity { get; set; }

        [JsonProperty("priority")]
        public string Priority { get; set; }
    }

    public class PackingServiceResult
    {
        public bool Success { get; set; }

        public string Error { get; set; }

        public PackingResponse Data { get; set; }
    }

    public class PackAssistantResult
    {
        public bool Success { get; set; }

        public bool IsTransient { get; set; }

        public string Error { get; set; }

        public JObject Data { get; set; }
    }

    public class PackingAssistantService
    {
        private static readonly HttpClient _http = CreateClient();

        private static HttpClient CreateClient()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

            return new HttpClient
            {
                Timeout = Timeout.InfiniteTimeSpan
            };
        }

        private static readonly Dictionary<string, string> CountryAliases =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                // Canadian provinces/territories sometimes returned as country
                ["Quebec"] = "Canada",
                ["Québec"] = "Canada",
                ["Ontario"] = "Canada",
                ["British Columbia"] = "Canada",
                ["Alberta"] = "Canada",
                ["Manitoba"] = "Canada",
                ["Saskatchewan"] = "Canada",
                ["Nova Scotia"] = "Canada",
                ["New Brunswick"] = "Canada",
                ["Newfoundland and Labrador"] = "Canada",
                ["Prince Edward Island"] = "Canada",

                // UK constituent countries / aliases
                ["Scotland"] = "United Kingdom",
                ["England"] = "United Kingdom",
                ["Wales"] = "United Kingdom",
                ["Northern Ireland"] = "United Kingdom",
                ["UK"] = "United Kingdom",
                ["U.K."] = "United Kingdom",
                ["Great Britain"] = "United Kingdom",

                // US aliases / states
                ["USA"] = "United States",
                ["U.S.A."] = "United States",
                ["US"] = "United States",
                ["U.S."] = "United States",
                ["Hawaii"] = "United States",

                // Common country name variants
                ["UAE"] = "United Arab Emirates",
                ["U.A.E."] = "United Arab Emirates",
                ["Holland"] = "Netherlands",
                ["Czechia"] = "Czech Republic",
                ["Republic of Korea"] = "South Korea",
                ["Korea"] = "South Korea",
                ["Türkiye"] = "Turkey",
                ["Turkiye"] = "Turkey"
            };

        private static string NormalizeCountry(string country)
        {
            if (string.IsNullOrWhiteSpace(country)) return country;
            string trimmed = country.Trim();
            return CountryAliases.TryGetValue(trimmed, out string mapped) ? mapped : trimmed;
        }

        public async Task<PackAssistantResult> PackAsync(
            JObject request,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (!AiSettings.IsPackAssistantReady)
                return PackFail("The new Packing Assistant is not connected. Please configure its URL and API key in Web.secrets.config.");

            if (request == null)
                return PackFail("Packing request is empty.");

            if (request["destination"] == null || request["trip"] == null)
                return PackFail("Packing request must include destination and trip details.");

            string reqCity = "";
            string reqCountry = "";
            var payload = (JObject)request.DeepClone();
            if (payload["destination"] is JObject destObj)
            {
                reqCity = destObj["city"] != null ? destObj["city"].ToString() : "";
                if (destObj["country"] != null)
                {
                    string rawCountry = destObj["country"].ToString();
                    reqCountry = NormalizeCountry(rawCountry);
                    if (!string.Equals(rawCountry.Trim(), reqCountry, StringComparison.Ordinal))
                    {
                        Trace.TraceInformation("[PackingAssistant] Normalized country '{0}' -> '{1}' for city '{2}'.", rawCountry, reqCountry, reqCity);
                    }
                    destObj["country"] = reqCountry;
                }
            }

            // Guard against misconfigured base URL that already ends with /pack
            string baseUrl = AiSettings.PackAssistantApiUrl.TrimEnd('/');
            if (baseUrl.EndsWith("/pack", StringComparison.OrdinalIgnoreCase))
                return PackFail("AI:PackAssistantApiUrl must be the base URL only (e.g. https://…). Do not include /pack in the configured URL.");

            string packEndpoint = baseUrl + "/pack";

            // Align server upstream timeout (50s) below browser AbortController (65s)
            // and IIS executionTimeout (110s) so retries never overlap in-flight work.
            int seconds = Math.Min(Math.Max(AiSettings.TimeoutSeconds, 30), 50);

            try
            {
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(seconds)))
                using (var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token, cancellationToken))
                using (var msg = new HttpRequestMessage(HttpMethod.Post, packEndpoint))
                {
                    msg.Headers.Add("X-API-Key", AiSettings.PackAssistantApiKey);

                    msg.Content = new StringContent(
                        payload.ToString(Formatting.None),
                        Encoding.UTF8,
                        "application/json"
                    );

                    using (var resp = await _http.SendAsync(msg, linkedCts.Token).ConfigureAwait(false))
                    {
                        string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        int code = (int)resp.StatusCode;

                        if (code == 401 || code == 403)
                        {
                            Trace.TraceError("[PackingAssistant] Auth failure HTTP {0} from {1}.", code, packEndpoint);
                            return PackFail("Invalid or expired Packing Assistant API key. Please check Web.secrets.config.");
                        }

                        if (code == 404)
                        {
                            // The API returns HTTP 404 for two distinct reasons:
                            // 1. Destination geocoding failure  → body has "code": "destination_not_found"
                            // 2. Route truly missing            → body has no such code
                            string notFoundCode = ReadErrorCode(body);
                            if (notFoundCode == "destination_not_found")
                            {
                                string detail = ReadPackDetail(body);
                                Trace.TraceWarning("[PackingAssistant] Destination geocoding failed for '{0}, {1}': {2}", reqCity, reqCountry, detail);
                                return PackFail(string.IsNullOrWhiteSpace(detail) || detail == "Invalid input."
                                    ? "We could not find your destination on the map. Please check the spelling of the city and country, then try again."
                                    : detail);
                            }
                            Trace.TraceError("[PackingAssistant] Endpoint not found HTTP 404 at {0}.", packEndpoint);
                            return PackFail("The Packing Assistant /pack endpoint was not found (HTTP 404). The API was called at: " + packEndpoint + ". Please verify AI:PackAssistantApiUrl in Web.secrets.config.");
                        }

                        if (code == 400 || code == 422)
                        {
                            string detail = ReadPackDetail(body);
                            Trace.TraceWarning("[PackingAssistant] Validation error HTTP {0} for '{1}, {2}': {3}", code, reqCity, reqCountry, detail);
                            return PackFail("The Packing Assistant did not accept the supplied trip details: " + detail);
                        }

                        if (code == 429)
                        {
                            Trace.TraceWarning("[PackingAssistant] Rate limit HTTP 429.");
                            return PackFail("Packing API rate limit reached. Please wait and try again.");
                        }

                        if (code == 502 || code == 503 || code == 504)
                        {
                            Trace.TraceWarning("[PackingAssistant] Upstream unavailable HTTP {0}.", code);
                            return PackFail("The Packing Assistant service is waking up or temporarily unavailable. Please try again in a minute.", true);
                        }

                        if (!resp.IsSuccessStatusCode)
                        {
                            Trace.TraceError("[PackingAssistant] Unexpected HTTP {0} for '{1}, {2}'.", code, reqCity, reqCountry);
                            return PackFail("The Packing Assistant returned HTTP " + code + ".");
                        }

                        if (string.IsNullOrWhiteSpace(body))
                            return PackFail("The Packing Assistant returned an empty body.");

                        string trimmed = body.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');

                        if (trimmed.Length == 0)
                            return PackFail("The Packing Assistant returned an empty body.");

                        if (trimmed[0] == '[')
                            return PackFail("The Packing Assistant returned a JSON array instead of a JSON object. This usually means the /pack endpoint is misconfigured on the API server.");

                        if (trimmed[0] != '{')
                            return PackFail("The Packing Assistant returned an unexpected response (not JSON).");

                        JObject data;
                        try
                        {
                            data = JObject.Parse(body);
                        }
                        catch (JsonException ex)
                        {
                            return PackFail("The Packing Assistant returned invalid JSON: " + ex.Message);
                        }

                        if (data == null)
                            return PackFail("The Packing Assistant returned no data.");

                        JToken groupsToken = data["groups"];
                        JToken mlToken = data["ml_items"];
                        JToken essToken = data["essentials"];
                        JToken extraToken = data["extra_weather_suggestions"];

                        if (groupsToken != null && !(groupsToken is JArray))
                            return PackFail("The Packing Assistant response has a non-array 'groups' field.");

                        if (mlToken != null && !(mlToken is JArray))
                            return PackFail("The Packing Assistant response has a non-array 'ml_items' field.");

                        if (essToken != null && !(essToken is JArray))
                            return PackFail("The Packing Assistant response has a non-array 'essentials' field.");

                        if (extraToken != null && !(extraToken is JArray))
                            return PackFail("The Packing Assistant response has a non-array 'extra_weather_suggestions' field.");

                        bool hasGroups = groupsToken is JArray groupsArr && groupsArr.Count > 0;
                        bool hasMl = mlToken is JArray mlArr && mlArr.Count > 0;
                        bool hasEss = essToken is JArray essArr && essArr.Count > 0;
                        bool hasExtra = extraToken is JArray extraArr && extraArr.Count > 0;

                        if (!hasGroups && !hasMl && !hasEss && !hasExtra)
                            return PackFail("The Packing Assistant returned no packing items for this destination and trip. Please check the city and country, or try different trip dates.");

                        return new PackAssistantResult { Success = true, Data = data };
                    }
                }
            }
            catch (OperationCanceledException)
            {
                Trace.TraceWarning("[PackingAssistant] Request timed out or cancelled after {0}s for '{1}, {2}'.", seconds, reqCity, reqCountry);
                return PackFail("Packing request timed out. The service may be waking up. Please try again.", !cancellationToken.IsCancellationRequested);
            }
            catch (HttpRequestException ex)
            {
                Trace.TraceError("[PackingAssistant] Network error for '{0}, {1}': {2}", reqCity, reqCountry, ex.GetType().Name);
                return PackFail("Could not reach the new Packing Assistant. Check your internet connection.", true);
            }
            catch (JsonException ex)
            {
                Trace.TraceError("[PackingAssistant] JSON parse error for '{0}, {1}': {2}", reqCity, reqCountry, ex.Message);
                return PackFail("The Packing Assistant response could not be read.");
            }
            catch (Exception ex)
            {
                Trace.TraceError("[PackingAssistant] Unexpected {0} for '{1}, {2}': {3}", ex.GetType().Name, reqCity, reqCountry, ex.Message);
                return PackFail("Something went wrong while generating your packing list.");
            }
        }

        private static string ReadPackDetail(string body)
        {
            try
            {
                var detail = JObject.Parse(body)["detail"];
                if (detail == null) return "Invalid input.";
                if (detail.Type == JTokenType.String) return detail.ToString();

                if (detail is JArray)
                {
                    var first = detail.First;
                    var message = first != null ? first["msg"] : null;
                    return message != null ? message.ToString() : "Invalid input.";
                }
                return "Invalid input.";
            }
            catch
            {
                return "Invalid input.";
            }
        }

        // Returns the "code" field from a JSON error body, or null if absent/unparseable.
        private static string ReadErrorCode(string body)
        {
            try
            {
                var code = JObject.Parse(body)["code"];
                return code?.Type == JTokenType.String ? code.ToString() : null;
            }
            catch { return null; }
        }

        private static PackAssistantResult PackFail(string message, bool isTransient = false)
            => new PackAssistantResult { Success = false, IsTransient = isTransient, Error = message };

        public async Task<PackingServiceResult> GenerateAsync(PackingRequest req)
        {
            if (!AiSettings.IsPackingReady)
                return Fail("The legacy Packing Assistant is not connected.");

            if (req == null) return Fail("Invalid packing request.");

            req.Destination = Sanitise(req.Destination, 200);
            req.Weather = Sanitise(req.Weather, 200);
            req.SpecialNeeds = Sanitise(req.SpecialNeeds, 500);

            if (string.IsNullOrWhiteSpace(req.Destination))
                return Fail("Please enter a destination.");

            int seconds = Math.Max(AiSettings.TimeoutSeconds, 30);

            try
            {
                string body = JsonConvert.SerializeObject(req);

                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(seconds)))
                using (var msg = new HttpRequestMessage(HttpMethod.Post, AiSettings.PackingApiUrl))
                {
                    msg.Headers.TryAddWithoutValidation("Authorization", "Bearer " + AiSettings.ApiKey);
                    msg.Content = new StringContent(body, Encoding.UTF8, "application/json");

                    using (var resp = await _http.SendAsync(msg, cts.Token).ConfigureAwait(false))
                        return await HandleResponse(resp).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                return Fail("The request timed out. Please try again.");
            }
            catch (HttpRequestException)
            {
                return Fail("Could not reach the legacy AI service. Check your internet connection.");
            }
            catch (Exception)
            {
                return Fail("An unexpected error occurred while generating the packing list.");
            }
        }

        private async Task<PackingServiceResult> HandleResponse(HttpResponseMessage resp)
        {
            string raw = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);

            if (resp.StatusCode == HttpStatusCode.Unauthorized ||
                resp.StatusCode == HttpStatusCode.Forbidden)
                return Fail("Invalid or expired legacy AI API key.");

            if ((int)resp.StatusCode == 429)
                return Fail("Rate limit reached. Please wait and try again.");

            if (!resp.IsSuccessStatusCode)
                return Fail("The legacy AI service returned HTTP " + (int)resp.StatusCode + ".");

            try
            {
                var data = JsonConvert.DeserializeObject<PackingResponse>(raw);

                if (data == null || data.Categories == null || data.Categories.Count == 0)
                    return Fail("The legacy AI returned an incomplete packing list.");

                return new PackingServiceResult { Success = true, Data = data };
            }
            catch (JsonException)
            {
                return Fail("The legacy AI response could not be read.");
            }
        }

        private static PackingServiceResult Fail(string message)
            => new PackingServiceResult { Success = false, Error = message };

        private static string Sanitise(string value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            value = value.Trim();

            var builder = new StringBuilder(value.Length);
            foreach (char c in value)
            {
                if (!char.IsControl(c) || c == '\n' || c == '\r') builder.Append(c);
            }

            value = builder.ToString();
            return value.Length > maxLength ? value.Substring(0, maxLength) : value;
        }
    }
}