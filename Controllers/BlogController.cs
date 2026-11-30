using System;
using System.Data.Entity;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using TourwebsiteFYP.DB_data_models;
using TourwebsiteFYP.Filter;
using TourwebsiteFYP.Helpers;

namespace TourwebsiteFYP.Controllers
{
    public class BlogController : Controller
    {
        private readonly Demo_DevDBEntities _context = new Demo_DevDBEntities();

        private int? GetCurrentUserId()
        {
            if (Session["UserId"] == null) return null;
            int id;
            return int.TryParse(Session["UserId"].ToString(), out id) ? id : (int?)null;
        }

        private bool IsCurrentUserAdmin()
        {
            if (Session["UserTypeId"] == null) return false;
            int typeId;
            return int.TryParse(Session["UserTypeId"].ToString(), out typeId) && typeId == 1;
        }

        private bool CanModifyBlog(Blog blog)
        {
            if (blog == null) return false;
            if (IsCurrentUserAdmin()) return true;
            int? uid = GetCurrentUserId();
            if (!uid.HasValue) return false;
            // Old blogs with AuthorId == null are treated as written by Admin
            return blog.AuthorId.HasValue && blog.AuthorId.Value == uid.Value;
        }

        //  BLOG INDEX (Public)
        public ActionResult Index()
        {
            var blogs = CacheHelper.GetOrAdd(CacheHelper.KeyBlogsList, 10, () =>
            {
                _context.Configuration.ProxyCreationEnabled = false;
                return _context.Blogs
                    .Include("User")
                    .AsNoTracking()
                    .OrderByDescending(b => b.CreatedDate)
                    .Take(50)
                    .ToList();
            });
            return View(blogs);
        }

        //  BLOG DETAILS (Public)
        public ActionResult Details(int id)
        {
            var blog = _context.Blogs
                .Include("User")
                .AsNoTracking()
                .FirstOrDefault(b => b.BlogId == id);

            if (blog == null) return HttpNotFound();

            ViewBag.RelatedBlogs = _context.Blogs
                .AsNoTracking()
                .Where(b => b.BlogId != id)
                .OrderByDescending(b => b.CreatedDate)
                .Take(2)
                .ToList();

            return View(blog);
        }

        //  HOMEPAGE BLOGS PARTIAL
        [OutputCache(Duration = 600, VaryByParam = "none")]
        public ActionResult HomepageBlogs()
        {
            var blogs = _context.Blogs
                .Include("User")
                .AsNoTracking()
                .OrderByDescending(b => b.CreatedDate)
                .Take(3)
                .ToList();
            return View(blogs);
        }

        //  MY BLOGS (Any logged-in user)
        [SessionAuthFilter]
        public ActionResult MyBlogs()
        {
            int? uid = GetCurrentUserId();
            if (!uid.HasValue) return RedirectToAction("Index", "Login");

            var myBlogs = _context.Blogs
                .Include("User")
                .AsNoTracking()
                .Where(b => b.AuthorId == uid.Value)
                .OrderByDescending(b => b.CreatedDate)
                .ToList();

            return View(myBlogs);
        }

        //  WRITE A BLOG - GET (Any logged-in user)
        [SessionAuthFilter]
        public ActionResult Create()
        {
            return View(new Blog());
        }

        //  WRITE A BLOG - POST (Any logged-in user)
        [SessionAuthFilter]
        [HttpPost]
        [ValidateAntiForgeryToken]
        [ValidateInput(false)]
        public ActionResult Create(string Title, string Content, HttpPostedFileBase img)
        {
            int? uid = GetCurrentUserId();
            if (!uid.HasValue) return RedirectToAction("Index", "Login");

            string cleanTitle = (Title ?? string.Empty).Trim();
            string cleanContent = BlogSafetyHelper.SanitizeHtml(Content);

            if (string.IsNullOrEmpty(cleanTitle))
                ModelState.AddModelError("Title", "Title is required.");
            else if (cleanTitle.Length > BlogSafetyHelper.MaxTitleLength)
                ModelState.AddModelError("Title", "Title cannot exceed 200 characters.");

            if (string.IsNullOrEmpty(cleanContent))
                ModelState.AddModelError("Content", "Content is required.");
            else if (cleanContent.Length > BlogSafetyHelper.MaxContentLength)
                ModelState.AddModelError("Content", "Content is too long.");

            string imagePath = null;
            if (img != null && img.ContentLength > 0)
            {
                string imgErr;
                imagePath = BlogSafetyHelper.SaveBlogImage(img, Server, out imgErr);
                if (!string.IsNullOrEmpty(imgErr))
                    ModelState.AddModelError("FeaturedImage", imgErr);
            }

            if (!ModelState.IsValid)
            {
                return View(new Blog { Title = cleanTitle, Content = Content });
            }

            var blog = new Blog
            {
                Title = cleanTitle,
                Content = cleanContent,
                AuthorId = uid.Value,
                FeaturedImage = imagePath,
                CreatedDate = DateTime.Now
            };

            _context.Blogs.Add(blog);
            _context.SaveChanges();

            TempData["SuccessMessage"] = "Your blog post has been published!";
            return RedirectToAction("MyBlogs");
        }

        //  EDIT BLOG - GET (Owner or Admin)
        [SessionAuthFilter]
        public ActionResult Edit(int id)
        {
            var blog = _context.Blogs.Find(id);
            if (blog == null) return HttpNotFound();

            if (!CanModifyBlog(blog))
            {
                TempData["ErrorMessage"] = "You do not have permission to edit that blog post.";
                return RedirectToAction("MyBlogs");
            }

            return View(blog);
        }

        //  EDIT BLOG - POST (Owner or Admin)
        [SessionAuthFilter]
        [HttpPost]
        [ValidateAntiForgeryToken]
        [ValidateInput(false)]
        public ActionResult Edit(int BlogId, string Title, string Content, HttpPostedFileBase img)
        {
            var existing = _context.Blogs.Find(BlogId);
            if (existing == null) return HttpNotFound();

            if (!CanModifyBlog(existing))
            {
                TempData["ErrorMessage"] = "You do not have permission to edit that blog post.";
                return RedirectToAction("MyBlogs");
            }

            string cleanTitle = (Title ?? string.Empty).Trim();
            string cleanContent = BlogSafetyHelper.SanitizeHtml(Content);

            if (string.IsNullOrEmpty(cleanTitle))
                ModelState.AddModelError("Title", "Title is required.");
            else if (cleanTitle.Length > BlogSafetyHelper.MaxTitleLength)
                ModelState.AddModelError("Title", "Title cannot exceed 200 characters.");

            if (string.IsNullOrEmpty(cleanContent))
                ModelState.AddModelError("Content", "Content is required.");
            else if (cleanContent.Length > BlogSafetyHelper.MaxContentLength)
                ModelState.AddModelError("Content", "Content is too long.");

            if (img != null && img.ContentLength > 0)
            {
                string imgErr;
                string newPath = BlogSafetyHelper.SaveBlogImage(img, Server, out imgErr);
                if (!string.IsNullOrEmpty(imgErr))
                    ModelState.AddModelError("FeaturedImage", imgErr);
                else if (!string.IsNullOrEmpty(newPath))
                    existing.FeaturedImage = newPath;
            }

            if (!ModelState.IsValid)
            {
                existing.Title = cleanTitle;
                existing.Content = Content;
                return View(existing);
            }

            existing.Title = cleanTitle;
            existing.Content = cleanContent;
            _context.SaveChanges();

            TempData["SuccessMessage"] = "Blog post updated successfully!";
            return RedirectToAction("MyBlogs");
        }

        //  DELETE BLOG - POST (Owner or Admin)
        [SessionAuthFilter]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Delete(int id)
        {
            var existing = _context.Blogs.Find(id);
            if (existing == null)
            {
                TempData["ErrorMessage"] = "Blog post not found.";
                return RedirectToAction("MyBlogs");
            }

            if (!CanModifyBlog(existing))
            {
                TempData["ErrorMessage"] = "You do not have permission to delete that blog post.";
                return RedirectToAction("MyBlogs");
            }

            _context.Blogs.Remove(existing);
            _context.SaveChanges();

            TempData["SuccessMessage"] = "Blog post deleted successfully!";
            return RedirectToAction("MyBlogs");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _context.Dispose();
            base.Dispose(disposing);
        }
    }
}
