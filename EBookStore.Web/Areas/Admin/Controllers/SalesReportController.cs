using EBookStore.Web.DTOs;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class SalesReportController : Controller
    {
        private readonly ISalesReportService _service;
        public SalesReportController(ISalesReportService service)
        {
            _service = service;
        }

        public async Task<IActionResult> Index(
            DateTime? fromDate, DateTime? toDate,
            string? orderStatus, string? paymentMethod,
            string? customer, int page = 1, int pageSize = 30)
        {
            var result = await _service.SearchAsync(fromDate, toDate, orderStatus, paymentMethod, customer, page, pageSize);

            ViewBag.Page = page;
            ViewBag.PageSize = pageSize;
            ViewBag.Total = result.Total;
            ViewBag.StartPage = 1; // can integrate your PaginationHelper
            ViewBag.EndPage = (int)Math.Ceiling((double)result.Total / pageSize);

            ViewBag.FromDate = fromDate?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = toDate?.ToString("yyyy-MM-dd");
            ViewBag.OrderStatus = orderStatus;
            ViewBag.PaymentMethod = paymentMethod;
            ViewBag.Customer = customer;

            return View(result.Items);
        }

        [HttpGet]
        public async Task<IActionResult> ExportExcel(
            DateTime? fromDate,
            DateTime? toDate,
            string? orderStatus,
            string? paymentMethod,
            string? customer)
        {
            var result = await _service.SearchAsync(
                fromDate, toDate, orderStatus, paymentMethod, customer, 1, int.MaxValue);

            using var workbook = new ClosedXML.Excel.XLWorkbook();
            var ws = workbook.Worksheets.Add("Sales Report");

            ws.Cell(1, 1).Value = "Order #";
            ws.Cell(1, 2).Value = "Customer";
            ws.Cell(1, 3).Value = "Book";
            ws.Cell(1, 4).Value = "Qty";
            ws.Cell(1, 5).Value = "Unit Price";
            ws.Cell(1, 6).Value = "Status";

            int row = 2;
            foreach (var item in result.Items)
            {
                ws.Cell(row, 1).Value = item.OrderId;
                ws.Cell(row, 2).Value = item.CustomerName;
                ws.Cell(row, 3).Value = item.BookTitle;
                ws.Cell(row, 4).Value = item.Quantity;
                ws.Cell(row, 5).Value = item.UnitPrice;
                ws.Cell(row, 6).Value = item.OrderStatus.ToString();
                row++;
            }

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            stream.Position = 0;

            return File(
                stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"SalesReport_{DateTime.Now:yyyyMMddHHmmss}.xlsx");
        }
    }
}
