using System;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using TourwebsiteFYP.Helpers;

namespace TourwebsiteFYP.Filter
{
    public class OwinSessionHydrationFilter : ActionFilterAttribute
    {
        public override void OnActionExecuting(ActionExecutingContext filterContext)
        {
            AuthSessionHelper.RestoreSession(filterContext.HttpContext);
            base.OnActionExecuting(filterContext);
        }
    }

    public class SessionAuthFilter : ActionFilterAttribute
    {
        public override void OnActionExecuting(ActionExecutingContext filterContext)
        {
            var response = filterContext.HttpContext.Response;
            response.Cache.SetCacheability(HttpCacheability.NoCache);
            response.Cache.SetNoStore();
            response.Cache.SetExpires(DateTime.UtcNow.AddYears(-1));

            bool isAuthenticated = AuthSessionHelper.RestoreSession(filterContext.HttpContext);
            var session = filterContext.HttpContext?.Session;
            if (!isAuthenticated || session == null || session["UserId"] == null)
            {
                string returnUrl = null;
                var req = filterContext.HttpContext?.Request;
                if (req != null && string.Equals(req.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase) && req.Url != null)
                {
                    returnUrl = req.Url.PathAndQuery;
                }

                string loginUrl = "/Login/Index";
                if (!string.IsNullOrEmpty(returnUrl))
                {
                    loginUrl += "?returnUrl=" + HttpUtility.UrlEncode(returnUrl);
                }

                filterContext.Result = new RedirectResult(loginUrl);
            }

            base.OnActionExecuting(filterContext);
        }
    }
}