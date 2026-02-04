using ClosedXML.Excel;
using EBookStore.Web.DTOs;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class BookPerformanceReportController : Controller
    {
        private readonly IBookPerformanceReportService _service;
        public BookPerformanceReportController(IBookPerformanceReportService service)
        {
            _service = service;
        }

        public async Task<IActionResult> Index(
            string? category, string? author, string? publisher,
            DateTime? fromDate, DateTime? toDate,
            int page = 1, int pageSize = 30)
        {
            var result = await _service.SearchAsync(category, author, publisher, fromDate, toDate, page, pageSize);

            ViewBag.Page = page;
            ViewBag.PageSize = pageSize;
            ViewBag.Total = result.Total;
            ViewBag.StartPage = 1;
            ViewBag.EndPage = (int)Math.Ceiling((double)result.Total / pageSize);

            ViewBag.Category = category;
            ViewBag.Author = author;
            ViewBag.Publisher = publisher;
            ViewBag.FromDate = fromDate?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = toDate?.ToString("yyyy-MM-dd");

            return View(result.Items);
        }

        public async Task<IActionResult> Export(
            string? category, string? author, string? publisher,
            DateTime? fromDate, DateTime? toDate)
        {
            var data = await _service.ExportAsync(
                category, author, publisher, fromDate, toDate);

            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Book Performance");

            ws.Cell(1, 1).Value = "Book";
            ws.Cell(1, 2).Value = "Author";
            ws.Cell(1, 3).Value = "Category";
            ws.Cell(1, 4).Value = "Units Sold";
            ws.Cell(1, 5).Value = "Revenue";
            ws.Cell(1, 6).Value = "Rating";

            int row = 2;
            foreach (var item in data)
            {
                ws.Cell(row, 1).Value = item.BookTitle;
                ws.Cell(row, 2).Value = item.Author;
                ws.Cell(row, 3).Value = item.Category;
                ws.Cell(row, 4).Value = item.TotalUnitsSold;
                ws.Cell(row, 5).Value = item.TotalRevenue;
                ws.Cell(row, 6).Value = item.AverageRating;
                row++;
            }

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            stream.Position = 0;

            return File(
                stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"BookPerformance_{DateTime.Now:yyyyMMddHHmmss}.xlsx"
            );
        }
    }
}
