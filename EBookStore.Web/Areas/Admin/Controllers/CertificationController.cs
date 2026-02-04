using EBookStore.Web.DTOs;
using EBookStore.Web.Helper;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class CertificationController : Controller
    {
        private readonly ICertificationService _service;

        public CertificationController(ICertificationService service)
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
            Certification model = id == 0 ? new Certification() : await _service.GetByIdAsync(id);
            ViewBag.Mode = mode; // view | edit
            return PartialView("_CreateEdit", model);
        }

        // Save AJAX
        [HttpPost]
        public async Task<IActionResult> Save(Certification model, List<IFormFile> imageFiles)
        {
            // 🔒 At least one image validation
            bool hasExistingImage = model.certification_images?
                .Any(x => !string.IsNullOrEmpty(x.image_url)) == true;

            bool hasNewImage = imageFiles != null && imageFiles.Any(f => f.Length > 0);

            if (!hasExistingImage && !hasNewImage)
            {
                ModelState.AddModelError(string.Empty, "At least one certification image is required.");
            }

            if (!ModelState.IsValid)
                return PartialView("_CreateEdit", model);

            bool exists = await _service.ExistsAsync(model.title, model.id);
            if (exists)
            {
                ModelState.AddModelError("title", "Certificate name already exists.");
                return PartialView("_CreateEdit", model);
            }

            if (model.id == 0)
                model.is_active = 1;

            await _service.SaveWithImagesAsync(model, imageFiles);
            return Json(new { success = true });
        }

        // Delete AJAX
        [HttpPost]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            await _service.DeleteAsync(id);
            return Json(new { success = true });
        }

        // Change Status AJAX
        [HttpPost]
        public async Task<IActionResult> ChangeStatus(int id)
        {
            var cert = await _service.GetByIdAsync(id);
            if (cert != null)
            {
                cert.is_active = (short)(cert.is_active == 1 ? 0 : 1);
                await _service.UpdateAsync(cert);
            }
            return Ok(cert?.is_active.ToString());
        }
    }
}
