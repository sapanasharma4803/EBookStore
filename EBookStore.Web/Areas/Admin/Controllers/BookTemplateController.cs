using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class BookTemplateController : Controller
    {
        private readonly IBookTemplateService _service;
        private readonly ICategoryService _categoryService;

        public BookTemplateController(
            IBookTemplateService service,
            ICategoryService categoryService)
        {
            _service = service;
            _categoryService = categoryService;
        }

        // -------- LIST --------
        public async Task<IActionResult> Index(string? search, int page = 1, int pageSize = 20)
        {
            var result = await _service.SearchAsync(search, page, pageSize);

            ViewBag.Search = search;
            ViewBag.Page = page;
            ViewBag.PageSize = pageSize;
            ViewBag.Total = result.Total;

            return View(result.Items);
        }

        // -------- CREATE / EDIT --------
        public async Task<IActionResult> CreateEdit(int id = 0, string mode = "edit")
        {
            var model = id == 0
                ? new BookTemplate()
                : await _service.GetByIdAsync(id) ?? new BookTemplate();

            ViewBag.Mode = mode; // ✅ MUST SET
            ViewBag.TemplateFormats = await _categoryService.GetAllActiveAsync();

            return PartialView("_CreateEdit", model);
        }

        // -------- SAVE --------
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(BookTemplate model)
        {
            try
            {
                bool isCreate = model.Id == 0;

                if (!ModelState.IsValid)
                {
                    ViewBag.Mode = "edit";
                    ViewBag.TemplateFormats = await _categoryService.GetAllActiveAsync();
                    return PartialView("_CreateEdit", model);
                }

                bool exists = await _service.ExistsNameAsync(model.Name, model.Id);
                if (exists)
                {
                    ModelState.AddModelError("Name", "Template name already exists.");
                    ViewBag.Mode = "edit";
                    ViewBag.TemplateFormats = await _categoryService.GetAllActiveAsync();
                    return PartialView("_CreateEdit", model);
                }

                if (isCreate)
                    await _service.AddAsync(model);
                else
                    await _service.UpdateAsync(model);

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.Message);
            }
        }

        // -------- DELETE --------
        [HttpPost]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            await _service.DeleteAsync(id);
            return Json(new { success = true });
        }

        // -------- STATUS --------
        [HttpPost]
        public async Task<IActionResult> ChangeStatus(int id)
        {
            var data = await _service.GetByIdAsync(id);
            if (data != null)
            {
                data.IsActive = !data.IsActive;
                await _service.UpdateAsync(data);
            }
            return Ok(data?.IsActive.ToString());
        }
    }
}
