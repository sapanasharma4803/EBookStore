using EBookStore.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class WebsiteSettingsController : Controller
    {
        private readonly MyDBContext _context;

        public WebsiteSettingsController(MyDBContext context)
        {
            _context = context;
        }
        public IActionResult Index()
        {
            var websiteSettings = _context.WebsiteSettings.FirstOrDefault(); // Assuming only one record exists
            if (websiteSettings == null)
            {
                return NotFound("Website settings not found.");
            }
            return View(websiteSettings);
        }
    }
}
