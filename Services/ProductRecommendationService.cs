using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Web;
using System.Web.Mvc;
using Newtonsoft.Json;
using TourwebsiteFYP.DB_data_models;
using TourwebsiteFYP.Helpers;

namespace TourwebsiteFYP.Services
{
    public class MatchedProductDto
    {
        [JsonProperty("productId")]
        public int ProductId { get; set; }

        [JsonProperty("productName")]
        public string ProductName { get; set; }

        [JsonProperty("category")]
        public string Category { get; set; }

        [JsonProperty("price")]
        public decimal Price { get; set; }

        [JsonProperty("formattedPrice")]
        public string FormattedPrice { get; set; }

        [JsonProperty("imageUrl")]
        public string ImageUrl { get; set; }

        [JsonProperty("webpImageUrl")]
        public string WebpImageUrl { get; set; }

        [JsonProperty("stockStatus")]
        public string StockStatus { get; set; }

        [JsonProperty("detailsUrl")]
        public string DetailsUrl { get; set; }
    }

    public class ProductMatchResult
    {
        [JsonProperty("itemName")]
        public string ItemName { get; set; }

        [JsonProperty("available")]
        public bool Available { get; set; }

        [JsonProperty("statusLabel")]
        public string StatusLabel { get; set; }

        [JsonProperty("product")]
        public MatchedProductDto Product { get; set; }
    }

    /// <summary>
    /// Application-level service that matches AI-generated packing items against
    /// the existing NexVoy Product catalog without modifying the AI model or DB schema.
    /// </summary>
    public class ProductRecommendationService
    {
        private const string AvailableLabel = "Available in NexVoy";
        private const string UnavailableLabel = "Not Available in Our Store";

        private static readonly HashSet<string> StopWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "a", "an", "the", "of", "for", "with", "and", "or", "in", "on", "to",
            "travel", "portable", "reusable", "compact", "lightweight", "universal",
            "extra", "spare", "pair", "pack", "personal", "basic", "essential"
        };

        private static readonly HashSet<string> AccessoryNouns = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "case", "cover", "strap", "lanyard", "mount", "tripod", "stand",
            "charger", "cable", "cord", "cleaner", "lens", "memory", "card",
            "buckle", "lace", "liner", "pouch", "sleeve", "protector"
        };

        private static readonly HashSet<string> FootwearNouns = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "shoe", "boot", "sneaker", "sandal", "slipper", "trainer", "footwear"
        };

        private static readonly Dictionary<string, string[]> PhraseSynonyms =
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["power bank"] = new[] { "power bank", "powerbank", "portable charger", "battery pack" },
                ["water bottle"] = new[] { "water bottle", "hydration bottle", "drinking bottle", "flask", "thermos" },
                ["sunglasses"] = new[] { "sunglasses", "sun glasses", "uv glasses", "polarized sunglasses" },
                ["backpack"] = new[] { "backpack", "daypack", "rucksack", "trekking pack" },
                ["travel adapter"] = new[] { "travel adapter", "power adapter", "plug adapter", "adapter" },
                ["camera"] = new[] { "camera", "action camera", "digital camera" },
                ["hiking shoes"] = new[] { "hiking shoe", "trekking shoe", "hiking boot", "trail shoe" },
                ["jacket"] = new[] { "jacket", "coat", "parka", "windbreaker", "fleece" },
                ["lantern"] = new[] { "lantern", "flashlight", "torch", "headlamp" },
                ["towel"] = new[] { "towel", "beach towel", "quick dry towel" },
                ["hat"] = new[] { "hat", "sun hat", "beach hat", "cap" },
                ["scarf"] = new[] { "scarf", "wool scarf", "silk scarf" },
                ["duffel bag"] = new[] { "duffel bag", "duffle bag", "travel bag", "weekender" },
                ["dry bag"] = new[] { "dry bag", "waterproof bag" },
                ["tent"] = new[] { "tent", "camping tent" },
                ["socks"] = new[] { "sock", "hiking sock" }
            };

        public Dictionary<string, ProductMatchResult> MatchItems(
            IEnumerable<string> itemNames,
            UrlHelper urlHelper,
            HttpServerUtilityBase server)
        {
            var results = new Dictionary<string, ProductMatchResult>(StringComparer.OrdinalIgnoreCase);
            if (itemNames == null)
            {
                return results;
            }

            var distinctItems = itemNames
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => n.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (distinctItems.Count == 0)
            {
                return results;
            }

            List<Product> catalog = LoadCatalogSafely();
            var usedProductIds = new HashSet<int>();

            foreach (string itemName in distinctItems)
            {
                ProductMatchResult match = MatchSingleItem(itemName, catalog, usedProductIds, urlHelper, server);
                results[itemName] = match;
                if (match.Available && match.Product != null)
                {
                    usedProductIds.Add(match.Product.ProductId);
                }
            }

            return results;
        }

        public static bool IsProductInStock(Product product)
        {
            if (product == null) return false;
            if (string.IsNullOrWhiteSpace(product.StockStatus)) return true;

            string status = product.StockStatus.Trim().ToLowerInvariant();
            if (status.Contains("out") || status.Contains("unavailable") ||
                status.Contains("sold") || status == "0" || status == "false")
            {
                return false;
            }

            return true;
        }

        private List<Product> LoadCatalogSafely()
        {
            try
            {
                return CacheHelper.GetOrAdd(CacheHelper.KeyProductsList, 10, () =>
                {
                    using (var db = new Demo_DevDBEntities())
                    {
                        db.Configuration.ProxyCreationEnabled = false;
                        return db.Products
                            .Include("ProductType")
                            .AsNoTracking()
                            .OrderByDescending(p => p.ProductId)
                            .ToList();
                    }
                }) ?? new List<Product>();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError(
                    "[ProductRecommendationService] Catalog load failed: " + ex.GetType().Name);
                return new List<Product>();
            }
        }

        private static ProductMatchResult MatchSingleItem(
            string itemName,
            List<Product> catalog,
            HashSet<int> usedProductIds,
            UrlHelper urlHelper,
            HttpServerUtilityBase server)
        {
            if (catalog == null || catalog.Count == 0)
            {
                return Unavailable(itemName);
            }

            string normItem = NormalizePhrase(itemName);
            if (string.IsNullOrEmpty(normItem))
            {
                return Unavailable(itemName);
            }

            List<string> itemTokens = TokenizeMeaningful(normItem);
            if (itemTokens.Count == 0)
            {
                return Unavailable(itemName);
            }

            Product bestMatch = null;
            double bestScore = 0.0;

            foreach (var product in catalog)
            {
                if (product == null || string.IsNullOrWhiteSpace(product.ProductName))
                    continue;

                // Never advertise out-of-stock products as available, and avoid duplicate recs
                if (!IsProductInStock(product))
                    continue;

                if (usedProductIds.Contains(product.ProductId))
                    continue;

                double score = ScoreMatch(normItem, itemTokens, product);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestMatch = product;
                }
            }

            // Require a meaningful relevance threshold so unrelated products never match
            if (bestMatch == null || bestScore < 0.65)
            {
                return Unavailable(itemName);
            }

            string detailsUrl = urlHelper != null
                ? urlHelper.Action("Details", "Product", new { id = bestMatch.ProductId })
                : "/Product/Details/" + bestMatch.ProductId;

            string imageUrl = urlHelper != null
                ? ImagePathHelper.EncodeUrlPath(bestMatch.ImageUrl, urlHelper)
                : (bestMatch.ImageUrl ?? "");

            string webpUrl = (urlHelper != null && server != null)
                ? ImagePathHelper.GetWebpUrlIfExists(bestMatch.ImageUrl, server, urlHelper)
                : "";

            return new ProductMatchResult
            {
                ItemName = itemName,
                Available = true,
                StatusLabel = AvailableLabel,
                Product = new MatchedProductDto
                {
                    ProductId = bestMatch.ProductId,
                    ProductName = bestMatch.ProductName,
                    Category = bestMatch.ProductType != null ? bestMatch.ProductType.TypeName : "Travel Gear",
                    Price = bestMatch.Price,
                    FormattedPrice = bestMatch.Price.ToString("0.00", CultureInfo.InvariantCulture),
                    ImageUrl = imageUrl,
                    WebpImageUrl = webpUrl,
                    StockStatus = string.IsNullOrWhiteSpace(bestMatch.StockStatus) ? "In Stock" : bestMatch.StockStatus,
                    DetailsUrl = detailsUrl
                }
            };
        }

        private static double ScoreMatch(string normItem, List<string> itemTokens, Product product)
        {
            string normProd = NormalizePhrase(product.ProductName);
            if (string.IsNullOrEmpty(normProd)) return 0.0;

            List<string> prodTokens = TokenizeMeaningful(normProd);
            if (prodTokens.Count == 0) return 0.0;

            string prodCategory = product.ProductType != null
                ? NormalizePhrase(product.ProductType.TypeName)
                : "";

            // 1. Guard against accessory false-positives (e.g. "Camera Strap" for "Camera")
            string itemHead = itemTokens[itemTokens.Count - 1];
            string prodHead = prodTokens[prodTokens.Count - 1];
            if (!AccessoryNouns.Contains(itemHead) && AccessoryNouns.Contains(prodHead))
            {
                return 0.0;
            }

            // 2. Guard critical qualifiers (waterproof/rain, neck pillow, footwear)
            if ((normItem.Contains("raincoat") || normItem.Contains("rain") || normItem.Contains("waterproof"))
                && !normProd.Contains("waterproof") && !normProd.Contains("rain"))
            {
                return 0.0;
            }

            if (itemTokens.Any(t => FootwearNouns.Contains(t)) &&
                !prodTokens.Any(t => FootwearNouns.Contains(t)))
            {
                return 0.0;
            }

            if (normItem.Contains("pillow") && !normProd.Contains("pillow"))
            {
                return 0.0;
            }

            if (normItem.Contains("school") && !normProd.Contains("school")
                || (!normItem.Contains("school") && normProd.Contains("school")))
            {
                return 0.0;
            }

            // 3. Exact normalized phrase match
            if (string.Equals(normItem, normProd, StringComparison.Ordinal))
            {
                return 1.0;
            }

            // 4. Synonym / canonical phrase match
            foreach (var group in PhraseSynonyms.Values)
            {
                bool itemInGroup = group.Any(syn => ContainsPhraseOrToken(normItem, syn));
                bool prodInGroup = group.Any(syn => ContainsPhraseOrToken(normProd, syn));
                if (itemInGroup && prodInGroup)
                {
                    return 0.92;
                }
            }

            // 5. Token overlap + head-noun match
            int shared = itemTokens.Count(t => prodTokens.Contains(t));
            if (shared == 0) return 0.0;

            bool headMatch = string.Equals(itemHead, prodHead, StringComparison.Ordinal) ||
                             prodTokens.Contains(itemHead);
            if (!headMatch) return 0.0;

            double coverage = (double)shared / itemTokens.Count;
            double bonus = (!string.IsNullOrEmpty(prodCategory) &&
                            itemTokens.Any(t => prodCategory.Contains(t)))
                ? 0.08
                : 0.0;

            return Math.Min(0.95, coverage * 0.85 + bonus);
        }

        private static bool ContainsPhraseOrToken(string haystack, string needle)
        {
            if (string.IsNullOrEmpty(haystack) || string.IsNullOrEmpty(needle))
                return false;
            return (" " + haystack + " ").IndexOf(" " + needle + " ", StringComparison.Ordinal) >= 0;
        }

        private static string NormalizePhrase(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;

            var sb = new StringBuilder(text.Length);
            bool lastSpace = false;

            foreach (char raw in text.Trim().ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(raw))
                {
                    sb.Append(raw);
                    lastSpace = false;
                }
                else if (!lastSpace)
                {
                    sb.Append(' ');
                    lastSpace = true;
                }
            }

            string normalized = sb.ToString().Trim();
            var tokens = normalized.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(SingularizeToken);
            return string.Join(" ", tokens);
        }

        private static List<string> TokenizeMeaningful(string normalizedPhrase)
        {
            return normalizedPhrase
                .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(t => !StopWords.Contains(t))
                .ToList();
        }

        private static string SingularizeToken(string token)
        {
            if (string.IsNullOrEmpty(token) || token.Length <= 3) return token;
            if (token == "sunglasses" || token == "glasses" || token == "shorts" ||
                token == "pants" || token == "gaiters" || token == "toiletries")
            {
                return token;
            }
            if (token.EndsWith("ies", StringComparison.Ordinal) && token.Length > 4)
            {
                return token.Substring(0, token.Length - 3) + "y";
            }
            if (token.EndsWith("s", StringComparison.Ordinal) && !token.EndsWith("ss", StringComparison.Ordinal))
            {
                return token.Substring(0, token.Length - 1);
            }
            return token;
        }

        private static ProductMatchResult Unavailable(string itemName)
        {
            return new ProductMatchResult
            {
                ItemName = itemName,
                Available = false,
                StatusLabel = UnavailableLabel,
                Product = null
            };
        }
    }
}

