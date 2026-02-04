using EBookStore.Web.DTOs;
using EBookStore.Web.Helper;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class SupportController : Controller
    {
        private readonly ISupportService _service;

        public SupportController(ISupportService service)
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

        public async Task<IActionResult> Delete(int id)
        {
            await _service.DeleteAsync(id);
            return RedirectToAction("Index");
        }

        public IActionResult Create() => View(new UserSupportDto());
    }
}
