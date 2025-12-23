using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class PublishersController : Controller
    {
        public IActionResult Index(string? search, bool? isActive, int page = 1, int pageSize = 30)
        {
            ViewBag.Search = search;
            ViewBag.IsActive = isActive;
            ViewBag.Page = page;
            ViewBag.PageSize = pageSize;
            ViewBag.Total = 0;
            return View();
        }
    }
}
