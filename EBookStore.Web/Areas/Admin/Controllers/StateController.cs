using EBookStore.Web.Helper;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class StateController : Controller
    {
        private readonly IStateService _service;

        public StateController(IStateService service)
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

            // Use the helper class to get pagination range
            var paginationRange = PaginationHelper.GetPaginationRange(result.Total, page, pageSize);

            // Pass the result to the view
            ViewBag.StartPage = paginationRange.startPage;
            ViewBag.EndPage = paginationRange.endPage;

            return View(result.Items);
        }

        public async Task<IActionResult> Edit(int id)
        {
            var data = await _service.GetByIdAsync(id);
            if (data == null) return NotFound();

            return View(data);
        }

        [HttpPost]
        public async Task<IActionResult> Edit(States model)
        {
            if (!ModelState.IsValid)
                return View(model);

            await _service.UpdateAsync(model);
            return RedirectToAction("Index");
        }

        public async Task<IActionResult> Delete(int id)
        {
            await _service.DeleteAsync(id);
            return RedirectToAction("Index");
        }

        // GET
        [HttpGet("/Admin/State/EditImage/{id}")]
        public async Task<IActionResult> EditImage(int id)
        {
            var state = await _service.GetByIdAsync(id);
            if (state == null) return NotFound();
            return PartialView("_EditImage", state);
        }

        // POST
        [HttpPost("/Admin/State/EditImage/{id}")]
        public async Task<IActionResult> EditImage(int id, IFormFile image)
        {
            if (image == null || image.Length == 0)
                return BadRequest("Image not received");

            await _service.UpdateStateImageAsync(id, image);
            var updated = await _service.GetByIdAsync(id);

            return Ok(new { imageUrl = updated.StateMap });
        }
    }
}
