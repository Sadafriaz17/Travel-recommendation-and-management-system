using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;

namespace TourwebsiteFYP.Helpers
{
    public static class BlogSafetyHelper
    {
        public const int MaxTitleLength = 200;
        public const int MaxContentLength = 50000;
        public const int MaxImageBytes = 2 * 1024 * 1024; // 2 MB

        private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".webp" };
        private static readonly string[] AllowedContentTypes = { "image/jpeg", "image/pjpeg", "image/png", "image/webp" };
        private static readonly string[] AllowedTags = { "p", "div", "br", "h1", "h2", "h3", "h4", "h5", "h6", "strong", "b", "em", "i", "u", "s", "ul", "ol", "li", "blockquote", "pre", "code", "a", "img" };

        /// <summary>
        /// Cleans blog HTML content to prevent XSS while preserving safe formatting tags.
        /// </summary>
        public static string SanitizeHtml(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return string.Empty;

            string cleaned = input;

            cleaned = Regex.Replace(cleaned, @"<!--[\s\S]*?-->|<![^>]*>", string.Empty, RegexOptions.IgnoreCase);

            // Remove dangerous paired tags along with their inner content
            cleaned = Regex.Replace(cleaned, @"<\s*(script|style|iframe|object|embed|form|svg|math)[^>]*>[\s\S]*?<\s*/\s*\1\s*>", string.Empty, RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"<\s*(script|style|iframe|object|embed|form|meta|link|base|svg|math)\b[^>]*\/?>", string.Empty, RegexOptions.IgnoreCase);

            // Filter remaining HTML tags against the allowlist
            cleaned = Regex.Replace(cleaned, @"<\s*(/?)\s*([a-zA-Z0-9]+)\b([^>]*)>", match =>
            {
                string slash = match.Groups[1].Value;
                string tag = match.Groups[2].Value.ToLowerInvariant();
                string attrs = match.Groups[3].Value;

                if (!AllowedTags.Contains(tag))
                    return string.Empty;

                if (slash == "/")
                    return "</" + tag + ">";

                if (tag == "br")
                    return "<br/>";

                if (tag == "a")
                {
                    string href = ExtractSafeUrl(attrs, "href");
                    if (string.IsNullOrEmpty(href))
                        return "<a>";
                    return "<a href=\"" + HttpUtility.HtmlAttributeEncode(href) + "\" target=\"_blank\" rel=\"noopener noreferrer\">";
                }

                if (tag == "img")
                {
                    string src = ExtractSafeUrl(attrs, "src");
                    if (string.IsNullOrEmpty(src))
                        return string.Empty;
                    string alt = ExtractPlainAttribute(attrs, "alt");
                    return "<img src=\"" + HttpUtility.HtmlAttributeEncode(src) + "\" alt=\"" + HttpUtility.HtmlAttributeEncode(alt) + "\" style=\"max-width:100%;height:auto;border-radius:8px;\" />";
                }

                string alignment = ExtractTextAlignment(attrs);
                return string.IsNullOrEmpty(alignment)
                    ? "<" + tag + ">"
                    : "<" + tag + " style=\"text-align:" + alignment + "\">";
            }, RegexOptions.IgnoreCase);

            return cleaned.Trim();
        }

        public static bool HasVisibleContent(string html)
        {
            if (string.IsNullOrWhiteSpace(html))
                return false;

            string text = Regex.Replace(html, @"<[^>]*>", " ");
            text = HttpUtility.HtmlDecode(text);
            return !string.IsNullOrWhiteSpace(text) || Regex.IsMatch(html, @"<img\b", RegexOptions.IgnoreCase);
        }

        public static string GetPlainText(string html)
        {
            string safeHtml = SanitizeHtml(html);
            string text = Regex.Replace(safeHtml, @"<[^>]*>", " ");
            text = HttpUtility.HtmlDecode(text);
            return Regex.Replace(text, @"\s+", " ").Trim();
        }

        private static string ExtractTextAlignment(string attrs)
        {
            var style = Regex.Match(attrs ?? string.Empty, @"\bstyle\s*=\s*(?:""([^""]*)""|'([^']*)')", RegexOptions.IgnoreCase);
            if (!style.Success)
                return null;

            string value = style.Groups[1].Success ? style.Groups[1].Value : style.Groups[2].Value;
            var alignment = Regex.Match(value, @"(?:^|;)\s*text-align\s*:\s*(left|right|center|justify)\s*(?:;|$)", RegexOptions.IgnoreCase);
            return alignment.Success ? alignment.Groups[1].Value.ToLowerInvariant() : null;
        }

        private static string ExtractSafeUrl(string attrs, string attrName)
        {
            if (string.IsNullOrEmpty(attrs)) return null;
            var m = Regex.Match(attrs, @"\b" + attrName + @"\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase);
            if (!m.Success) return null;

            string raw = (m.Groups[1].Success ? m.Groups[1].Value :
                          m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value).Trim();

            if (string.IsNullOrEmpty(raw)) return null;

            string lower = Regex.Replace(raw, @"\s+", "").ToLowerInvariant();
            if (lower.StartsWith("http://") || lower.StartsWith("https://") || lower.StartsWith("mailto:") ||
                (lower.StartsWith("/") && !lower.StartsWith("//")))
            {
                return raw;
            }
            return null;
        }

        private static string ExtractPlainAttribute(string attrs, string attrName)
        {
            if (string.IsNullOrEmpty(attrs)) return string.Empty;
            var m = Regex.Match(attrs, @"\b" + attrName + @"\s*=\s*(?:""([^""]*)""|'([^']*)')", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value + m.Groups[2].Value : string.Empty;
        }

        /// <summary>
        /// Validates and saves a blog cover image into ~/uploads/Blogs/ with a random filename.
        /// Returns the relative web path, or null if validation fails (with errorMessage set).
        /// </summary>
        public static string SaveBlogImage(HttpPostedFileBase file, HttpServerUtilityBase server, out string errorMessage)
        {
            errorMessage = null;
            if (file == null || file.ContentLength == 0)
                return null;

            if (file.ContentLength > MaxImageBytes)
            {
                errorMessage = "Cover image must be 2 MB or smaller.";
                return null;
            }

            string ext = (Path.GetExtension(file.FileName) ?? string.Empty).ToLowerInvariant();
            if (!AllowedExtensions.Contains(ext))
            {
                errorMessage = "Only JPG, PNG, and WebP images are allowed.";
                return null;
            }

            string contentType = (file.ContentType ?? string.Empty).ToLowerInvariant();
            if (!string.IsNullOrEmpty(contentType) && !AllowedContentTypes.Contains(contentType))
            {
                errorMessage = "Invalid image file type. Only JPG, PNG, and WebP are allowed.";
                return null;
            }

            string folder = server.MapPath("~/uploads/Blogs/");
            if (!Directory.Exists(folder))
                Directory.CreateDirectory(folder);

            string randomName = Guid.NewGuid().ToString("N") + ext;
            string fullPath = Path.Combine(folder, randomName);
            ImageOptimizationHelper.SaveOptimizedImage(file, fullPath, 1200, 78L, true);

            return "/uploads/Blogs/" + randomName;
        }
    }
}

