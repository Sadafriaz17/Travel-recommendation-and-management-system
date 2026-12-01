using System;
using System.Data.Entity;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using TourwebsiteFYP.DB_data_models;
using TourwebsiteFYP.Filter;
using TourwebsiteFYP.Helpers;

namespace TourwebsiteFYP.Areas.AdminArea.Controllers
{
    [SessionAuthFilter]
    [RoleAuthFilter(1)]
    public class ManageBlogsController : Controller
    {
        private readonly Demo_DevDBEntities _context = new Demo_DevDBEntities();

        public ActionResult Index()
        {
            ViewBag.ActiveMenu = "Blogs";
            var blogs = _context.Blogs
                .Include("User")
                .OrderByDescending(b => b.CreatedDate)
                .ToList();
            return View(blogs);
        }

        public ActionResult Create()
        {
            ViewBag.ActiveMenu = "Blogs";
            ViewBag.UserList = _context.Users.ToList();
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [ValidateInput(false)]
        public ActionResult Create(Blog Model, HttpPostedFileBase img)
        {
            ViewBag.ActiveMenu = "Blogs";

            string cleanTitle = (Model.Title ?? string.Empty).Trim();
            string cleanContent = BlogSafetyHelper.SanitizeHtml(Model.Content);

            if (string.IsNullOrEmpty(cleanTitle))
                ModelState.AddModelError("Title", "Title is required.");
            else if (cleanTitle.Length > BlogSafetyHelper.MaxTitleLength)
                ModelState.AddModelError("Title", "Title cannot exceed 200 characters.");

            if (!BlogSafetyHelper.HasVisibleContent(cleanContent))
                ModelState.AddModelError("Content", "Content is required.");
            else if (cleanContent.Length > BlogSafetyHelper.MaxContentLength)
                ModelState.AddModelError("Content", "Content is too long.");

            if (img != null && img.ContentLength > 0)
            {
                string imgErr;
                string savedPath = BlogSafetyHelper.SaveBlogImage(img, Server, out imgErr);
                if (!string.IsNullOrEmpty(imgErr))
                    ModelState.AddModelError("FeaturedImage", imgErr);
                else
                    Model.FeaturedImage = savedPath;
            }

            if (!ModelState.IsValid)
            {
                ViewBag.UserList = _context.Users.ToList();
                return View(Model);
            }

            if (!Model.AuthorId.HasValue && Session["UserId"] != null)
            {
                int uid;
                if (int.TryParse(Session["UserId"].ToString(), out uid))
                    Model.AuthorId = uid;
            }

            Model.Title = cleanTitle;
            Model.Content = cleanContent;
            Model.CreatedDate = DateTime.Now;

            _context.Blogs.Add(Model);
            _context.SaveChanges();

            // Invalidate public catalog cache so the new blog appears immediately
            CacheHelper.InvalidatePublicCatalog();

            TempData["SuccessMessage"] = "Blog post created successfully!";
            return RedirectToAction("Index");
        }

        public ActionResult Edit(int id)
        {
            ViewBag.ActiveMenu = "Blogs";
            var blog = _context.Blogs.Find(id);
            if (blog == null) return HttpNotFound();
            ViewBag.UserList = _context.Users.ToList();
            return View(blog);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [ValidateInput(false)]
        public ActionResult Edit(Blog Model, HttpPostedFileBase img)
        {
            ViewBag.ActiveMenu = "Blogs";
            var existing = _context.Blogs.Find(Model.BlogId);
            if (existing == null) return HttpNotFound();

            string cleanTitle = (Model.Title ?? string.Empty).Trim();
            string cleanContent = BlogSafetyHelper.SanitizeHtml(Model.Content);

            if (string.IsNullOrEmpty(cleanTitle))
                ModelState.AddModelError("Title", "Title is required.");
            else if (cleanTitle.Length > BlogSafetyHelper.MaxTitleLength)
                ModelState.AddModelError("Title", "Title cannot exceed 200 characters.");

            if (!BlogSafetyHelper.HasVisibleContent(cleanContent))
                ModelState.AddModelError("Content", "Content is required.");
            else if (cleanContent.Length > BlogSafetyHelper.MaxContentLength)
                ModelState.AddModelError("Content", "Content is too long.");

            if (img != null && img.ContentLength > 0)
            {
                string imgErr;
                string savedPath = BlogSafetyHelper.SaveBlogImage(img, Server, out imgErr);
                if (!string.IsNullOrEmpty(imgErr))
                    ModelState.AddModelError("FeaturedImage", imgErr);
                else
                    existing.FeaturedImage = savedPath;
            }

            if (!ModelState.IsValid)
            {
                ViewBag.UserList = _context.Users.ToList();
                return View(Model);
            }

            existing.Title = cleanTitle;
            existing.Content = cleanContent;
            existing.AuthorId = Model.AuthorId;

            _context.SaveChanges();

            // Invalidate public catalog cache so the update appears immediately
            CacheHelper.InvalidatePublicCatalog();

            TempData["SuccessMessage"] = "Blog post updated successfully!";
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Delete(int id)
        {
            var data = _context.Blogs.FirstOrDefault(x => x.BlogId == id);
            if (data != null)
            {
                _context.Blogs.Remove(data);
                _context.SaveChanges();

                // Invalidate public catalog cache so the deletion appears immediately
                CacheHelper.InvalidatePublicCatalog();

                TempData["SuccessMessage"] = "Blog post deleted successfully!";
            }
            else
            {
                TempData["ErrorMessage"] = "Blog post not found!";
            }
            return RedirectToAction("Index");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _context.Dispose();
            base.Dispose(disposing);
        }
    }
}
