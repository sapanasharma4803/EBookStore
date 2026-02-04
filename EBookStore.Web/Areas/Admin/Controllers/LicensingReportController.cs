using ClosedXML.Excel;
using EBookStore.Web.DTOs;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class LicensingReportController : Controller
    {
        private readonly ILicensingReportService _service;
        public LicensingReportController(ILicensingReportService service)
        {
            _service = service;
        }

        public async Task<IActionResult> Index(
            string? licenseType, string? partner, string? status,
            DateTime? fromDate, DateTime? toDate,
            int page = 1, int pageSize = 30)
        {
            var result = await _service.SearchAsync(licenseType, partner, status, fromDate, toDate, page, pageSize);

            ViewBag.Page = page;
            ViewBag.PageSize = pageSize;
            ViewBag.Total = result.Total;
            ViewBag.StartPage = 1;
            ViewBag.EndPage = (int)Math.Ceiling((double)result.Total / pageSize);

            ViewBag.LicenseType = licenseType;
            ViewBag.Partner = partner;
            ViewBag.Status = status;
            ViewBag.FromDate = fromDate?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = toDate?.ToString("yyyy-MM-dd");

            return View(result.Items);
        }

        public async Task<IActionResult> Export(
            string? licenseType, string? partner, string? status,
            DateTime? fromDate, DateTime? toDate)
        {
            var data = await _service.ExportAsync(
                licenseType, partner, status, fromDate, toDate);

            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Licensing Report");

            ws.Cell(1, 1).Value = "Book";
            ws.Cell(1, 2).Value = "License Type";
            ws.Cell(1, 3).Value = "Partner";
            ws.Cell(1, 4).Value = "Start Date";
            ws.Cell(1, 5).Value = "End Date";
            ws.Cell(1, 6).Value = "Max Users";
            ws.Cell(1, 7).Value = "Used Users";
            ws.Cell(1, 8).Value = "Status";
            ws.Cell(1, 9).Value = "Revenue";

            int row = 2;
            foreach (var item in data)
            {
                ws.Cell(row, 1).Value = item.FullName;
                ws.Cell(row, 2).Value = item.Email;
                ws.Cell(row, 3).Value = item.Organisation;
                ws.Cell(row, 4).Value = item.Designation;
                ws.Cell(row, 5).Value = item.MobileNo;
                ws.Cell(row, 6).Value = item.Address;
                ws.Cell(row, 7).Value = item.Query;
                row++;
            }

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            stream.Position = 0;

            return File(
                stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"LicensingReport_{DateTime.Now:yyyyMMddHHmmss}.xlsx"
            );
        }
    }
}
