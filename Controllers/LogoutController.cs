using System;
using System.Web;
using System.Web.Mvc;
using TourwebsiteFYP.Helpers;

namespace TourwebsiteFYP.Controllers
{
    public class LogoutController : Controller
    {
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Index()
        {
            AuthSessionHelper.SignOut(HttpContext);
            Session.Clear();
            Session.Abandon();

            Response.Cache.SetCacheability(HttpCacheability.NoCache);
            Response.Cache.SetNoStore();
            Response.Cache.SetExpires(System.DateTime.UtcNow.AddYears(-1));

            return RedirectToAction("Index", "Home");
        }
    }
}