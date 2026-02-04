using EBookStore.Web.Helper;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;
using EBookStore.Web.Models.Enum;
using EBookStore.Web.DTOs;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class OrdersController : Controller
    {
        private readonly IOrderService _service;

        public OrdersController(IOrderService service)
        {
            _service = service;
        }

        // ORDER LIST
        public async Task<IActionResult> Index(string? search, int page = 1, int pageSize = 30)
        {
            var result = await _service.SearchAsync(search, page, pageSize);

            ViewBag.Search = search;
            ViewBag.Page = page;
            ViewBag.PageSize = pageSize;
            ViewBag.Total = result.Total;

            var paginationRange = PaginationHelper
                .GetPaginationRange(result.Total, page, pageSize);

            ViewBag.StartPage = paginationRange.startPage;
            ViewBag.EndPage = paginationRange.endPage;

            return View(result.Items);
        }

        // ORDER DETAILS (Items)
        public async Task<IActionResult> Detail(int id)
        {
            var order = await _service.GetByIdAsync(id);
            if (order == null)
                return NotFound();

            return View(order);
        }

        // CHANGE ORDER STATUS (AJAX)
        [HttpPost]
        public async Task<IActionResult> ChangeStatus(int id, OrderStatus status)
        {
            await _service.UpdateStatusAsync(id, status);
            return Ok();
        }

        // DELETE ORDER (ADMIN)
        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            await _service.DeleteAsync(id);
            return RedirectToAction("Index");
        }
    }
}
