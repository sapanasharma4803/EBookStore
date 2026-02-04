using EBookStore.Web.DTOs;
using EBookStore.Web.Helper;
using EBookStore.Web.Models.Enum;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class TransactionController : Controller
    {
        private readonly ITransactionService _service;

        public TransactionController(ITransactionService service)
        {
            _service = service;
        }

        // =============================
        // LIST / INDEX PAGE
        // =============================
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

        // =============================
        // DETAILS PAGE
        // =============================
        public async Task<IActionResult> Details(long id)
        {
            var transaction = await _service.GetByIdAsync(id);

            if (transaction == null)
                return NotFound();

            return View(transaction);
        }

        // =============================
        // AJAX: UPDATE PAYMENT STATUS
        // =============================
        [HttpPost]
        public async Task<IActionResult> UpdatePaymentStatus(long id, PaymentStatus status)
        {
            var success = await _service.UpdatePaymentStatusAsync(id, status);

            if (success)
                return Json(new { success = true });

            return Json(new { success = false, message = "Transaction not found" });
        }

        // =============================
        // AJAX: UPDATE SHIPPING STATUS
        // =============================
        [HttpPost]
        public async Task<IActionResult> UpdateShippingStatus(long id, ShippingStatus status)
        {
            var success = await _service.UpdateShippingStatusAsync(id, status);

            if (success)
                return Json(new { success = true });

            return Json(new { success = false, message = "Transaction not found" });
        }
    }
}
