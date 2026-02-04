using EBookStore.Web.Helper;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class WebsiteSettingController : Controller
    {
        private readonly IWebsiteSettingService _service;

        public WebsiteSettingController(IWebsiteSettingService service)
        {
            _service = service;
        }

        // List with search & pagination
        public async Task<IActionResult> Index(int page = 1, int pageSize = 30)
        {
            var result = await _service.SearchAsync(page, pageSize);
           
            ViewBag.Page = page;
            ViewBag.PageSize = pageSize;
            ViewBag.Total = result.Total;

            var pagination = PaginationHelper.GetPaginationRange(result.Total, page, pageSize);
            ViewBag.StartPage = pagination.startPage;
            ViewBag.EndPage = pagination.endPage;

            return View(result.Items);
        }

        // Open modal for Create/Edit/View
        public async Task<IActionResult> CreateEdit(int id, string mode = "edit")
        {
            WebsiteSettings model = id == 0 ? new WebsiteSettings() : await _service.GetByIdAsync(id);
            ViewBag.Mode = mode; // view | edit
            return PartialView("_CreateEdit", model);
        }

        [HttpPost]
        public async Task<IActionResult> Save(WebsiteSettings model)
        {
            if (!ModelState.IsValid)
                return PartialView("_CreateEdit", model);

            await _service.UpdateAsync(model);
            return Json(new { success = true });
        }

        // Delete AJAX
        [HttpPost]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            await _service.DeleteAsync(id);
            return Json(new { success = true });
        }
    }
}
