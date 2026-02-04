using EBookStore.Web.DTOs;
using EBookStore.Web.Helper;
using EBookStore.Web.Models;
using EBookStore.Web.Models.Enum;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class CmsPageController : Controller
    {
        private readonly ICmsPageService _service;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public CmsPageController(ICmsPageService service, IHttpContextAccessor httpContextAccessor)
        {
            _service = service;
            _httpContextAccessor = httpContextAccessor;
        }

        // LIST / SEARCH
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

        // CREATE / EDIT MODAL
        public async Task<IActionResult> CreateEdit(int id, string mode = "edit")
        {
            var model = id == 0 ? new cms_pages() : await _service.GetByIdAsync(id);
            ViewBag.Mode = mode;
            return PartialView("_CreateEdit", model);
        }

        // SAVE (ADD / UPDATE)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(cms_pages model)
        {
            bool isNew = model.PageId == 0;

            // Conditional file validation
            if (model.BannerFile == null)
            {
                ModelState.AddModelError("BannerFile", "Banner image is required.");
                return PartialView("_CreateEdit", model);
            }                
            if (model.FigureFile == null)
            {
                ModelState.AddModelError("FigureFile", "Figure image is required.");
                return PartialView("_CreateEdit", model);
            }                

            if (!ModelState.IsValid)
                return PartialView("_CreateEdit", model);

            // Set Title from selected Slug if empty
            if (string.IsNullOrEmpty(model.Title) && CmsPageOptions.Pages.Any(x => x.Value == model.Slug))
            {
                model.Title = CmsPageOptions.Pages.First(x => x.Value == model.Slug).Text;
            }

            // Check duplicate page
            bool exists = await _service.ExistsAsync(model.Title, model.PageId);
            if (exists)
            {
                ModelState.AddModelError("Slug", "Page already exists.");
                return PartialView("_CreateEdit", model);
            }

            //Build full hosting URL
            var request = _httpContextAccessor.HttpContext!.Request;
            var baseUrl = $"{request.Scheme}://{request.Host}";          

            // Save uploaded files
            if (model.BannerFile != null)
                model.Banner_Image = $"{baseUrl}"+await FileHelper.Save(model.BannerFile, "cmspage");

            if (model.FigureFile != null)
                model.Figure_Image = $"{baseUrl}" + await FileHelper.Save(model.FigureFile, "cmspage");

            // Add or Update
            if (isNew)
            {
                model.PageId = await _service.AddAsync(model);
            }
            else
            {
                await _service.UpdateAsync(model);
            }

            // Return JSON for AJAX
            return Json(new
            {
                success = true,
                pageId = model.PageId,
                title = model.Title,
                slug = model.Slug,
                bannerImage = model.Banner_Image,
                figureImage = model.Figure_Image
            });
        }

        // DELETE
        [HttpPost]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            await _service.DeleteAsync(id);
            return Json(new { success = true });
        }
    }
}
