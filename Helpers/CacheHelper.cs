using System;
using System.Web;
using System.Web.Caching;

namespace TourwebsiteFYP.Helpers
{
    /// <summary>
    /// Lightweight in-memory cache helper backed by ASP.NET HttpRuntime.Cache.
    /// Used to cache read-only public lists (destinations, packages, products, categories)
    /// for 5-15 minutes and invalidate them when an admin edits data.
    /// </summary>
    public static class CacheHelper
    {
        public const string KeyPackagesList     = "Public_Packages_List";
        public const string KeyDestinationsList = "Public_Destinations_List";
        public const string KeyProductsList     = "Public_Products_List";
        public const string KeyProductTypes     = "Public_ProductTypes_List";
        public const string KeyBlogsList        = "Public_Blogs_List";

        public static T GetOrAdd<T>(string key, int minutes, Func<T> factory) where T : class
        {
            var cache = HttpRuntime.Cache;
            if (cache != null)
            {
                var existing = cache[key] as T;
                if (existing != null)
                    return existing;
            }

            var value = factory();
            if (cache != null && value != null)
            {
                cache.Insert(
                    key,
                    value,
                    null,
                    DateTime.UtcNow.AddMinutes(minutes),
                    Cache.NoSlidingExpiration
                );
            }
            return value;
        }

        public static void Remove(string key)
        {
            HttpRuntime.Cache?.Remove(key);
        }

        public static void InvalidatePublicCatalog()
        {
            Remove(KeyPackagesList);
            Remove(KeyDestinationsList);
            Remove(KeyProductsList);
            Remove(KeyProductTypes);
            Remove(KeyBlogsList);
        }
    }
}

