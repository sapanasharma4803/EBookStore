using ClosedXML.Excel;
using EBookStore.Web.DTOs;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class CustomerReportController : Controller
    {
        private readonly ICustomerReportService _service;
        public CustomerReportController(ICustomerReportService service)
        {
            _service = service;
        }

        public async Task<IActionResult> Index(
            DateTime? fromDate, DateTime? toDate,
            string? status, string? search,
            int page = 1, int pageSize = 30)
        {
            var result = await _service.SearchAsync(fromDate, toDate, status, search, page, pageSize);

            ViewBag.Page = page;
            ViewBag.PageSize = pageSize;
            ViewBag.Total = result.Total;
            ViewBag.StartPage = 1;
            ViewBag.EndPage = (int)Math.Ceiling((double)result.Total / pageSize);

            ViewBag.FromDate = fromDate?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = toDate?.ToString("yyyy-MM-dd");
            ViewBag.Status = status;
            ViewBag.Search = search;

            return View(result.Items);
        }

        public async Task<IActionResult> Export(
            DateTime? fromDate, DateTime? toDate,
            string? status, string? search)
        {
            var data = await _service.ExportAsync(fromDate, toDate, status, search);

            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Customers");

            ws.Cell(1, 1).Value = "Name";
            ws.Cell(1, 2).Value = "Email";
            ws.Cell(1, 3).Value = "Mobile";
            ws.Cell(1, 4).Value = "Total Orders";
            ws.Cell(1, 5).Value = "Total Spent";
            ws.Cell(1, 6).Value = "Status";

            int row = 2;
            foreach (var item in data)
            {
                ws.Cell(row, 1).Value = item.FullName;
                ws.Cell(row, 2).Value = item.Email;
                ws.Cell(row, 3).Value = item.MobileNo;
                ws.Cell(row, 4).Value = item.TotalOrders;
                ws.Cell(row, 5).Value = item.TotalAmountSpent;
                ws.Cell(row, 6).Value = item.Status;
                row++;
            }

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            stream.Position = 0;

            return File(
                stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"CustomerReport_{DateTime.Now:yyyyMMddHHmmss}.xlsx"
            );
        }
    }
}
