using EBookStore.Web.Helper;
using EBookStore.Web.Models;
using EBookStore.Web.Models.Enum;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class SocialLinkController : Controller
    {
        private readonly ISocialLinkService _service;

        public SocialLinkController(ISocialLinkService service)
        {
            _service = service;
        }

        // List with search & pagination
        public async Task<IActionResult> Index(string? search, int page = 1, int pageSize = 30)
        {
            var result = await _service.SearchAsync(search, page, pageSize);

            ViewBag.Search = search;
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
            SocialLink model = id == 0 ? new SocialLink() : await _service.GetByIdAsync(id);
            ViewBag.Mode = mode; // view | edit
            return PartialView("_CreateEdit", model);
        }

        // Save AJAX
        [HttpPost]
        public async Task<IActionResult> Save(SocialLink model)
        {
            if (!ModelState.IsValid)
                return PartialView("_CreateEdit", model);

            // Duplicate check
            bool existName = await _service.ExistsNameAsync(model.Name, model.Id);
            bool existUrl = await _service.ExistsUrlAsync(model.Url, model.Id);
            if (existName)
            {
                if (!string.IsNullOrEmpty(model.Name))
                    ModelState.AddModelError("Name", "Social media name already exists.");
                
                return PartialView("_CreateEdit", model);
            }
            if (existUrl)
            {
                if (!string.IsNullOrEmpty(model.Url))
                    ModelState.AddModelError("Url", "Social media URL already exists.");

                return PartialView("_CreateEdit", model);
            }

            if (model.Id == 0)
                await _service.AddAsync(model);
            else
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

        [HttpPost]
        public async Task<IActionResult> ChangeStatus(int id)
        {
            var socialLink = await _service.GetByIdAsync(id);
            if (socialLink != null)
            {
                socialLink.Status = socialLink.Status == true
                                  ? false
                                  : true;
                await _service.UpdateAsync(socialLink);
            }
            return Ok(socialLink?.Status.ToString());
        }
    }
}
