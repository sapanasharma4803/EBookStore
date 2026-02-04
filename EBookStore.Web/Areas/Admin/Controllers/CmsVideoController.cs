using EBookStore.Web.DTOs;
using EBookStore.Web.Helper;
using EBookStore.Web.Models;
using EBookStore.Web.Models.Enum;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class CmsVideoController : Controller
    {
        private readonly ICmsVideoService _service;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public CmsVideoController(ICmsVideoService service, IHttpContextAccessor httpContextAccessor)
        {
            _service = service;
            _httpContextAccessor = httpContextAccessor;
        }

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

        public async Task<IActionResult> CreateEdit(int id, string mode = "edit")
        {
            var model = id == 0
                ? new cms_video_pages()
                : await _service.GetByIdAsync(id) ?? new cms_video_pages();

            ViewBag.Mode = mode;
            ViewBag.PageOptions = CmsVideoPageOptions.Pages;

            return PartialView("_CreateEdit", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(cms_video_pages model, IFormFile? bannerFile)
        {
            if (!ModelState.IsValid)
                return PartialView("_CreateEdit", model);

            // Handle banner file upload
            if (bannerFile != null && bannerFile.Length > 0)
            {
                var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot/upload/cmsvideo");
                if (!Directory.Exists(uploadsFolder))
                    Directory.CreateDirectory(uploadsFolder);

                var fileName = $"{Guid.NewGuid()}{Path.GetExtension(bannerFile.FileName)}";
                var filePath = Path.Combine(uploadsFolder, fileName);

                using (var stream = new FileStream(filePath, FileMode.Create))
                {
                    await bannerFile.CopyToAsync(stream);
                }

                //Build full hosting URL
                var request = _httpContextAccessor.HttpContext!.Request;
                var baseUrl = $"{request.Scheme}://{request.Host}";
                model.banner_image = $"{baseUrl}/uploads/cmsvideo/{fileName}";
            }

            model.title = CmsVideoPageOptions.Pages.First(x => x.Value == model.slug).Text;

            bool exists = await _service.ExistsAsync(model.slug, model.video_page_id);
            if (exists)
            {
                ModelState.AddModelError("slug", "Page already exists.");
                return PartialView("_CreateEdit", model);
            }

            if (model.video_page_id == 0)
                await _service.AddAsync(model);
            else
                await _service.UpdateAsync(model);

            return Json(new
            {
                success = true,
                redirectUrl = Url.Action("Index", "CmsVideo", new { area = "Admin" })
            });
        }

        [HttpPost]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            await _service.DeleteAsync(id);
            return Json(new { success = true });
        }
    }
}
