using EBookStore.Web.Helper;
using EBookStore.Web.Models;
using EBookStore.Web.Models.Enum;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class CustomersController : Controller
    {
        private readonly ICustomerService _service;

        public CustomersController(ICustomerService service)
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

            var paginationRange = PaginationHelper.GetPaginationRange(result.Total, page, pageSize);

            ViewBag.StartPage = paginationRange.startPage;
            ViewBag.EndPage = paginationRange.endPage;

            return View(result.Items);
        }

        public async Task<IActionResult> Delete(int id)
        {
            await _service.DeleteAsync(id);
            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> ChangeStatus(int id)
        {
            var customer = await _service.GetByIdAsync(id);
            if (customer != null)
            {
                customer.Status = customer.Status == CustomerStatus.Active
                                  ? CustomerStatus.Inactive
                                  : CustomerStatus.Active;
                await _service.UpdateAsync(customer);
            }
            return Ok(customer?.Status.ToString());
        }
    }
}
