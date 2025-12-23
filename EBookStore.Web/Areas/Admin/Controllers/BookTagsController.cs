using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class BookTagsController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
