using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using System.Web.UI;
using TourwebsiteFYP.DB_data_models;
using TourwebsiteFYP.Filter;
using TourwebsiteFYP.Helpers;

namespace TourwebsiteFYP.Controllers
{
    public class ProductController : Controller
    {
        Demo_DevDBEntities _context = new Demo_DevDBEntities();

        // All Products Page
        public ActionResult Index()
        {
            var products = CacheHelper.GetOrAdd(CacheHelper.KeyProductsList, 10, () =>
            {
                _context.Configuration.ProxyCreationEnabled = false;
                return _context.Products
                    .Include("ProductType")
                    .Include("Vendor")
                    .AsNoTracking()
                    .OrderByDescending(p => p.ProductId)
                    .Take(60)
                    .ToList();
            });

            ViewBag.ProductTypes = CacheHelper.GetOrAdd(CacheHelper.KeyProductTypes, 15, () =>
            {
                _context.Configuration.ProxyCreationEnabled = false;
                return _context.ProductTypes.AsNoTracking().ToList();
            });

            ViewBag.ProductsJson = Newtonsoft.Json.JsonConvert.SerializeObject(products.Select(p => new
            {
                id = p.ProductId,
                name = p.ProductName,
                typeId = p.ProductTypeId,
                typeName = p.ProductType != null ? p.ProductType.TypeName : "Uncategorized",
                price = p.Price,
                desc = p.Description ?? "",
                img = ImagePathHelper.EncodeUrlPath(p.ImageUrl, Url),
                webpImg = ImagePathHelper.GetWebpUrlIfExists(p.ImageUrl, Server, Url),
                rating = p.Rating,
                reviewCount = p.ReviewCount,
                stockStatus = p.StockStatus ?? "",
                vendorName = p.Vendor != null ? p.Vendor.VendorName : ""
            }));

            return View(products);
        }

        // Homepage Product Widget
        [OutputCache(Duration = 600, VaryByParam = "none")]
        public ActionResult HomepageProducts()
        {
            var products = _context.Products
                .Include("ProductType")
                .Include("Vendor")
                .AsNoTracking()
                .OrderByDescending(p => p.ProductId)
                .Take(4)
                .ToList();

            return View(products);
        }

        // Product Details Page
        public ActionResult Details(int id)
        {
            var product = _context.Products
                .Include("ProductType")
                .Include("Vendor")
                .AsNoTracking()
                .FirstOrDefault(p => p.ProductId == id);

            if (product == null)
            {
                return HttpNotFound();
            }

            // Current User
            User user = null;
            if (Session["UserId"] != null)
            {
                int userId = Convert.ToInt32(Session["UserId"]);
                user = _context.Users.AsNoTracking().FirstOrDefault(u => u.UserId == userId);
            }

            ViewBag.User = user;
            ViewBag.ProductTypes = _context.ProductTypes.AsNoTracking().ToList();

            return View(product);
        }

        // Related Products
        public ActionResult RelatedProducts(int productTypeId, int productId)
        {
            var products = _context.Products
                .Include("ProductType")
                .Include("Vendor")
                .AsNoTracking()
                .Where(p => p.ProductTypeId == productTypeId &&
                            p.ProductId != productId)
                .OrderByDescending(p => p.ProductId)
                .Take(4)
                .ToList();

            return View(products);
        }

        // Product Categories
        public ActionResult Categories()
        {
            var categories = _context.ProductTypes.AsNoTracking().ToList();
            return View(categories);
        }

        // Products By Category
        public ActionResult CategoryProducts(int id)
        {
            var products = _context.Products
                .Include("ProductType")
                .Include("Vendor")
                .AsNoTracking()
                .Where(p => p.ProductTypeId == id)
                .ToList();

            ViewBag.CategoryId = id;

            return View(products);
        }

        // Dropdown Categories Partial View
        public ActionResult CategoriesDropdown()
        {
            var categories = _context.ProductTypes.ToList();
            return PartialView(categories);
        }

        // Search Products
        public ActionResult Search(int ProductTypeId, string Search)
        {
            var products = _context.Products
                .Include("ProductType")
                .Include("Vendor")
                .Where(p =>
                    (string.IsNullOrEmpty(Search) ||
                     p.ProductName.ToLower().Contains(Search.ToLower()))
                    &&
                    (ProductTypeId == 0 ||
                     p.ProductTypeId == ProductTypeId))
                .ToList();

            return View(products);
        }
    }
}