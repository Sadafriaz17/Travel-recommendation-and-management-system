using System.Web;
using System.Web.Mvc;
using TourwebsiteFYP.Filter;

namespace TourwebsiteFYP
{
    public class FilterConfig
    {
        public static void RegisterGlobalFilters(GlobalFilterCollection filters)
        {
            filters.Add(new OwinSessionHydrationFilter());
            filters.Add(new HandleErrorAttribute());
        }
    }
}
