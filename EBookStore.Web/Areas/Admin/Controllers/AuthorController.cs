using EBookStore.Web.Helper;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class AuthorController : Controller
    {
        private readonly IAuthorService _service;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public AuthorController(
            IAuthorService service, 
            IHttpContextAccessor httpContextAccessor)
        {
            _service = service;
            _httpContextAccessor = httpContextAccessor;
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
            Author model = id == 0 ? new Author() : await _service.GetByIdAsync(id);
            ViewBag.Mode = mode; // view | edit
            return PartialView("_CreateEdit", model);
        }

        // Save AJAX
        [HttpPost]
        public async Task<IActionResult> Save(Author model)
        {
            if (!ModelState.IsValid)
                return PartialView("_CreateEdit", model);

            // Duplicate name check
            bool existName = await _service.ExistsAsync(model.name, model.id);
            if (existName && !string.IsNullOrEmpty(model.name))
            {
                ModelState.AddModelError("name", "Author name already exists.");
                return PartialView("_CreateEdit", model);
            }

            if (model.id == 0)
            {
                model.IsActive = 1; // ✅ Default Active for new records
            }

            // Handle file upload
            if (model.ProfileImageFile != null && model.ProfileImageFile.Length > 0)
            {
                // Example: save file to wwwroot/uploads/authors
                var fileName = Guid.NewGuid() + Path.GetExtension(model.ProfileImageFile.FileName);
                var filePath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot/upload/author", fileName);

                using (var stream = new FileStream(filePath, FileMode.Create))
                {
                    await model.ProfileImageFile.CopyToAsync(stream);
                }

                //Build full hosting URL
                var request = _httpContextAccessor.HttpContext!.Request;
                var baseUrl = $"{request.Scheme}://{request.Host}";
                model.profile_image = $"{baseUrl}" + "/upload/author/" + fileName;
            }

            if (model.id == 0)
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
            var author = await _service.GetByIdAsync(id);
            if (author != null)
            {
                // Convert short to bool
                author.IsActive = (short)(author.IsActive == 0 ? 1 : 0);
                await _service.UpdateAsync(author);
            }
            return Ok(author?.IsActive.ToString());
        }
    }
}
