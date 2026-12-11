using System.Diagnostics;
using System.Security.Claims;
using System.Web;
using Microsoft.AspNet.Identity;
using Microsoft.Owin;
using Microsoft.Owin.Security;

namespace TourwebsiteFYP.Helpers
{
    /// <summary>
    /// Reads the logged-in user from the session.
    ///
    /// After a successful login the app stores these session keys
    /// (see LoginController):
    ///     UserId, UserName, UserTypeId  and VendorId (vendors only).
    ///
    /// UserTypeIds used in this project:
    ///     1 = Admin, 2 = Customer, 3 = Vendor, 4 = Manager, 5 = Customer.
    /// </summary>
    public static class SessionHelper
    {
        /// <summary>Id of the logged-in user, or 0 when nobody is logged in.</summary>
        public static int GetUserId()
        {
            return ToInt(HttpContext.Current.Session["UserId"]);
        }

        /// <summary>Full name of the logged-in user, or an empty string.</summary>
        public static string GetUserName()
        {
            object name = HttpContext.Current.Session["UserName"];
            return name == null ? string.Empty : name.ToString();
        }

        /// <summary>UserTypeId of the logged-in user, or 0 when nobody is logged in.</summary>
        public static int GetUserTypeId()
        {
            return ToInt(HttpContext.Current.Session["UserTypeId"]);
        }

        /// <summary>
        /// VendorId of the logged-in vendor, or null when the user is not a
        /// vendor / has no vendor record yet.
        /// </summary>
        public static int? GetVendorId()
        {
            int vendorId = ToInt(HttpContext.Current.Session["VendorId"]);
            return vendorId > 0 ? vendorId : (int?)null;
        }

        /// <summary>True when a user is logged in.</summary>
        public static bool IsLoggedIn()
        {
            return HttpContext.Current.Session["UserId"] != null;
        }

        /// <summary>Converts a session value to an int (0 when it is missing or not a number).</summary>
        private static int ToInt(object value)
        {
            int number;
            if (value == null) return 0;
            int.TryParse(value.ToString(), out number);
            return number;
        }
    }

    public static class AuthSessionHelper
    {
        public const string UserTypeIdClaim = "urn:nexvoy:user_type_id";
        public const string VendorIdClaim = "urn:nexvoy:vendor_id";

        public static void SignIn(HttpContextBase context, int userId, string userName,
                                  int userTypeId, int? vendorId, bool isPersistent)
        {
            var identity = new ClaimsIdentity(DefaultAuthenticationTypes.ApplicationCookie,
                                              ClaimTypes.Name, ClaimTypes.Role);
            identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, userId.ToString()));
            identity.AddClaim(new Claim(ClaimTypes.Name, userName ?? string.Empty));
            identity.AddClaim(new Claim(ClaimTypes.Role, userTypeId.ToString()));
            identity.AddClaim(new Claim(UserTypeIdClaim, userTypeId.ToString()));

            if (vendorId.HasValue)
            {
                identity.AddClaim(new Claim(VendorIdClaim, vendorId.Value.ToString()));
            }

            context.GetOwinContext().Authentication.SignIn(
                new AuthenticationProperties { IsPersistent = isPersistent, AllowRefresh = true },
                identity);
        }

        public static bool RestoreSession(HttpContextBase context)
        {
            bool hasSession = context?.Session != null;
            bool hasAuthCookie = context?.Request?.Cookies?[".NEXVOY.Auth"] != null;
            bool hadSessionUserId = hasSession && context.Session["UserId"] != null;
            string path = context?.Request?.Url?.AbsolutePath ?? "";

            if (!hasSession)
            {
                if (hasAuthCookie)
                {
                    Trace.TraceWarning(
                        "[Auth] RestoreSession failed (no Session): path={0} hasAuthCookie=True",
                        path);
                }
                return false;
            }

            var identity = context.GetOwinContext().Authentication.User?.Identity as ClaimsIdentity;
            bool owinAuthenticated = identity != null && identity.IsAuthenticated;
            string authType = identity?.AuthenticationType ?? "none";

            if (!owinAuthenticated || authType != DefaultAuthenticationTypes.ApplicationCookie)
            {
                if (hasAuthCookie || hadSessionUserId)
                {
                    Trace.TraceWarning(
                        "[Auth] RestoreSession rejected OWIN identity: path={0} hasAuthCookie={1} owinAuth={2} authType={3} hadSessionUserId={4}",
                        path, hasAuthCookie, owinAuthenticated, authType, hadSessionUserId);
                }
                ClearAuthenticationSession(context.Session);
                return false;
            }

            int userId;
            int userTypeId;
            if (!int.TryParse(identity.FindFirst(ClaimTypes.NameIdentifier)?.Value, out userId)
                || !int.TryParse(identity.FindFirst(UserTypeIdClaim)?.Value, out userTypeId))
            {
                Trace.TraceWarning(
                    "[Auth] RestoreSession failed (missing/invalid claims): path={0} hasAuthCookie={1} owinAuth=True",
                    path, hasAuthCookie);
                ClearAuthenticationSession(context.Session);
                return false;
            }

            context.Session["UserId"] = userId;
            context.Session["UserName"] = identity.Name ?? string.Empty;
            context.Session["UserTypeId"] = userTypeId;

            int vendorId;
            string vendorIdValue = identity.FindFirst(VendorIdClaim)?.Value;
            context.Session["VendorId"] = int.TryParse(vendorIdValue, out vendorId)
                ? (object)vendorId
                : null;

            return true;
        }

        private static void ClearAuthenticationSession(HttpSessionStateBase session)
        {
            session["UserId"] = null;
            session["UserName"] = null;
            session["UserTypeId"] = null;
            session["VendorId"] = null;
        }

        public static void SignOut(HttpContextBase context)
        {
            context.GetOwinContext().Authentication.SignOut(
                DefaultAuthenticationTypes.ApplicationCookie,
                DefaultAuthenticationTypes.ExternalCookie);
        }
    }
}
