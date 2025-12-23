using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class ContentController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
        public IActionResult SocialLinks()
        {
            return View();
        }
        public IActionResult Update(int id)
        {
            return View();
        }
    }
}
