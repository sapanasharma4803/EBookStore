using EBookStore.Web.Helper;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class RoleController : Controller
    {
        private readonly IRoleService _service;

        public RoleController(IRoleService service)
        {
            _service = service;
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
            Role model = id == 0
                ? new Role()
                : await _service.GetByIdAsync(id);

            ViewBag.Mode = mode; // view | edit
            return PartialView("_CreateEdit", model);
        }

        [HttpPost]
        public async Task<IActionResult> Save(Role model)
        {
            if (!ModelState.IsValid)
                return PartialView("_CreateEdit", model);

            bool exists = await _service.ExistsAsync(model.Name, model.Id);

            if (exists)
            {
                ModelState.AddModelError("Name", "Role name already exists.");
                return PartialView("_CreateEdit", model);
            }

            if (model.Id == 0)
                await _service.AddAsync(model);
            else
                await _service.UpdateAsync(model);

            return Json(new { success = true });
        }

        [HttpPost]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            await _service.DeleteAsync(id);
            return Json(new { success = true });
        }
    }
}
