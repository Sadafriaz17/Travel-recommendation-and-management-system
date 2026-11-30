using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;
using System.Web.Caching;
using System.Web.Mvc;

namespace TourwebsiteFYP.Helpers
{
    /// <summary>
    /// Resolves, URL-encodes, and verifies local image paths (including WebP siblings)
    /// so srcset and src attributes never 404 or fail HTML srcset parsing.
    /// </summary>
    public static class ImagePathHelper
    {
        private static readonly Regex RasterExtRegex =
            new Regex(@"\.(png|jpg|jpeg)(\?.*)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Resolves a stored image path to an application URL and safely encodes
        /// path segments (spaces, commas, parentheses, brackets) for src and srcset.
        /// </summary>
        public static string EncodeUrlPath(string rawUrl, UrlHelper urlHelper)
        {
            if (string.IsNullOrWhiteSpace(rawUrl))
            {
                return string.Empty;
            }

            string normalized = rawUrl.Replace('\\', '/').Trim();

            if (normalized.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                normalized.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                normalized.StartsWith("//", StringComparison.Ordinal))
            {
                return normalized.Replace(" ", "%20");
            }

            // Separate query string if present
            string query = string.Empty;
            int qIdx = normalized.IndexOf('?');
            if (qIdx >= 0)
            {
                query = normalized.Substring(qIdx);
                normalized = normalized.Substring(0, qIdx);
            }

            string appRel = normalized.StartsWith("~/", StringComparison.Ordinal)
                ? normalized
                : (normalized.StartsWith("/", StringComparison.Ordinal) ? "~" + normalized : "~/" + normalized);

            string resolved = urlHelper != null ? urlHelper.Content(appRel) : appRel.TrimStart('~');
            string encodedPath = EncodeSegments(resolved);

            return encodedPath + query;
        }

        /// <summary>
        /// Returns the encoded .webp sibling URL ONLY if the .webp file actually exists on disk.
        /// Existence checks are cached in HttpRuntime.Cache to avoid repeated disk I/O.
        /// </summary>
        public static string GetWebpUrlIfExists(string rawUrl, HttpServerUtilityBase server, UrlHelper urlHelper)
        {
            if (string.IsNullOrWhiteSpace(rawUrl) || server == null)
            {
                return string.Empty;
            }

            string normalized = rawUrl.Replace('\\', '/').Trim();
            if (normalized.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                normalized.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                normalized.StartsWith("//", StringComparison.Ordinal))
            {
                return string.Empty;
            }

            // Strip query string before checking disk file
            int qIdx = normalized.IndexOf('?');
            string pathOnly = qIdx >= 0 ? normalized.Substring(0, qIdx) : normalized;

            if (!RasterExtRegex.IsMatch(pathOnly))
            {
                return string.Empty;
            }

            string webpPathOnly = RasterExtRegex.Replace(pathOnly, ".webp");
            string appRelWebp = webpPathOnly.StartsWith("~/", StringComparison.Ordinal)
                ? webpPathOnly
                : (webpPathOnly.StartsWith("/", StringComparison.Ordinal) ? "~" + webpPathOnly : "~/" + webpPathOnly);

            string cacheKey = "WebpExists_" + appRelWebp.ToLowerInvariant();
            object cached = HttpRuntime.Cache[cacheKey];
            bool exists;

            if (cached is bool)
            {
                exists = (bool)cached;
            }
            else
            {
                exists = false;
                try
                {
                    string physicalPath = server.MapPath(appRelWebp);
                    exists = !string.IsNullOrEmpty(physicalPath) && File.Exists(physicalPath);
                }
                catch
                {
                    exists = false;
                }

                HttpRuntime.Cache.Insert(
                    cacheKey,
                    exists,
                    null,
                    DateTime.UtcNow.AddHours(6),
                    Cache.NoSlidingExpiration);
            }

            return exists ? EncodeUrlPath(appRelWebp, urlHelper) : string.Empty;
        }

        private static string EncodeSegments(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            bool leadingSlash = path.StartsWith("/", StringComparison.Ordinal);
            var segments = path.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(seg => Uri.EscapeDataString(Uri.UnescapeDataString(seg)));

            return (leadingSlash ? "/" : string.Empty) + string.Join("/", segments);
        }
    }
}

