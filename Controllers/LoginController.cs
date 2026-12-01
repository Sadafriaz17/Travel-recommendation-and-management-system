using System;
using System.Linq;
using System.Web.Mvc;
using TourwebsiteFYP.DB_data_models;
using TourwebsiteFYP.Helpers;

namespace TourwebsiteFYP.Controllers
{
    public class LoginController : Controller
    {
        private readonly Demo_DevDBEntities _context = new Demo_DevDBEntities();

        public ActionResult Index(string returnUrl = null)
        {
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Index(string Email, string Password, bool RememberMe = false, string ReturnUrl = null)
        {
            if (string.IsNullOrWhiteSpace(Email) || string.IsNullOrWhiteSpace(Password))
            {
                TempData["LoginError"] = "Email and password are required.";
                return RedirectToAction("Index", new { returnUrl = SafeReturnUrl(ReturnUrl) });
            }

            var user = _context.Users.FirstOrDefault(u => u.Email.ToLower() == Email.Trim().ToLower());

            // Google-only accounts have PasswordHash == null or empty.
            // Show a friendly message instead of the generic failure.
            if (user != null && string.IsNullOrEmpty(user.PasswordHash))
            {
                TempData["LoginError"] = "This account uses Google Sign-In - please use the \"Continue with Google\" button instead.";
                return RedirectToAction("Index", new { returnUrl = SafeReturnUrl(ReturnUrl) });
            }

            if (user == null || !PasswordHelper.VerifyPassword(Password, user.PasswordHash))
            {
                TempData["LoginError"] = "Invalid email or password.";
                return RedirectToAction("Index", new { returnUrl = SafeReturnUrl(ReturnUrl) });
            }

            // Preserve the session keys used by existing controllers and views.
            Session["UserId"]     = user.UserId;
            Session["UserName"]   = user.FullName;
            Session["UserTypeId"] = user.UserTypeId;

            int? vendorId = null;
            if (user.UserTypeId == 3 && !string.IsNullOrWhiteSpace(user.FullName))
            {
                var vendor = _context.Vendors
                                 .FirstOrDefault(v => v.VendorName.Contains(user.FullName));
                vendorId = vendor?.VendorId;
            }
            Session["VendorId"] = vendorId;

            AuthSessionHelper.SignIn(HttpContext, user.UserId, user.FullName,
                                     user.UserTypeId, vendorId, RememberMe);

            if (RememberMe && !string.IsNullOrWhiteSpace(user.Email))
            {
                Response.Cookies.Add(new System.Web.HttpCookie("RememberedEmail", user.Email)
                {
                    Expires = DateTime.Now.AddDays(30)
                });
            }

            if (!string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl))
            {
                return Redirect(ReturnUrl);
            }

            // Route to the role-specific dashboard instead of the public Home page.
            return RedirectToAction("Index", "DashboardRouter", new { area = "AdminArea" });
        }

        private string SafeReturnUrl(string returnUrl)
        {
            return !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _context.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
