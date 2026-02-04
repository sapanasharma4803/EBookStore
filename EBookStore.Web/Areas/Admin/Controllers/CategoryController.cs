using EBookStore.Web.Helper;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class CategoryController : Controller
    {
        private readonly ICategoryService _service;
        private readonly IWebHostEnvironment _env;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public CategoryController(
            ICategoryService service, 
            IWebHostEnvironment env,
            IHttpContextAccessor httpContextAccessor)
        {
            _service = service;
            _env = env;
            _httpContextAccessor = httpContextAccessor;
        }

        // ---------------- LIST ----------------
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

        // ---------------- CREATE / EDIT / VIEW ----------------
        public async Task<IActionResult> CreateEdit(int id, string mode = "edit")
        {
            Category model = id == 0
                ? new Category()
                : await _service.GetByIdAsync(id) ?? new Category();

            ViewBag.Mode = mode; // view | edit
            ViewBag.ParentCategories = await _service.GetAllActiveAsync();
            ViewBag.CategoryTypes = new List<string> { "By Genre", "By Format" };

            return PartialView("_CreateEdit", model);
        }

        // ---------------- SAVE (AJAX) ----------------
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(Category model)
        {
            bool isCreate = model.Id == 0;

            // Image required only on create
            if (!isCreate)
            {
                ModelState.Remove(nameof(model.CategoryImageFile));
                ModelState.Remove(nameof(model.BannerImageFile));
            }

            if (!ModelState.IsValid)
            {
                ViewBag.Mode = "edit";
                ViewBag.ParentCategories = await _service.GetAllActiveAsync();
                ViewBag.CategoryTypes = new List<string> { "By Genre", "By Format" };
                return PartialView("_CreateEdit", model);
            }
            if (model.Id == 0)
            {
                model.IsActive = true;
            }

            // Duplicate name check
            bool exists = await _service.ExistsNameAsync(model.Name, model.Id);
            if (exists)
            {
                ModelState.AddModelError("Name", "Category name already exists.");
                ViewBag.ParentCategories = await _service.GetAllActiveAsync();
                ViewBag.CategoryTypes = new List<string> { "By Genre", "By Format" };
                return PartialView("_CreateEdit", model);
            }

            // ---------------- IMAGE UPLOAD ----------------
            if (model.CategoryImageFile != null)
                model.Category_Image = SaveFile(model.CategoryImageFile, "category");

            if (model.BannerImageFile != null)
                model.Banner_Image = SaveFile(model.BannerImageFile, "category_banner");

            // ---------------- SAVE ----------------
            if (isCreate)
                await _service.AddAsync(model);
            else
                await _service.UpdateAsync(model);

            return Json(new { success = true });
        }

        // ---------------- DELETE (AJAX) ----------------
        [HttpPost]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            await _service.DeleteAsync(id);
            return Json(new { success = true });
        }

        // ---------------- STATUS TOGGLE ----------------
        [HttpPost]
        public async Task<IActionResult> ChangeStatus(int id)
        {
            var category = await _service.GetByIdAsync(id);
            if (category != null)
            {
                category.IsActive = !category.IsActive;
                await _service.UpdateAsync(category);
            }
            return Ok(category?.IsActive.ToString());
        }

        // ---------------- FILE SAVE HELPER ----------------
        private string SaveFile(IFormFile file, string folder)
        {
            var dir = Path.Combine(_env.WebRootPath, "upload", folder);
            Directory.CreateDirectory(dir);

            var fileName = Guid.NewGuid() + Path.GetExtension(file.FileName);
            var path = Path.Combine(dir, fileName);

            using var stream = new FileStream(path, FileMode.Create);
            file.CopyTo(stream);

            //Build full hosting URL
            var request = _httpContextAccessor.HttpContext!.Request;
            var baseUrl = $"{request.Scheme}://{request.Host}";
            var imageUrl = $"{baseUrl}/upload/{folder}/{fileName}";
            return imageUrl;
        }
    }
}
