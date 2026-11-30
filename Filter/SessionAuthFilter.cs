using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using System.Web.Mvc;

namespace TourwebsiteFYP.Filter
{
    public class SessionAuthFilter : ActionFilterAttribute
    {
        public override void OnActionExecuting(ActionExecutingContext filterContext)
        {
            var session = filterContext.HttpContext?.Session;
            if (session == null || session["UserId"] == null)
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