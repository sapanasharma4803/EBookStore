using EBookStore.Web.DTOs;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class DashboardController : Controller
    {
        private readonly IDashboardService _dashboardService;

        public DashboardController(IDashboardService dashboardService)
        {
            _dashboardService = dashboardService;
        }

        public async Task<IActionResult> Index(DashboardFilterType filter = DashboardFilterType.All)
        {
            var vm = await _dashboardService.GetDashboardAsync(filter);
            return View(vm);
        }

        // 🔹 AJAX – Daily / Weekly / Monthly
        [HttpGet]
        public async Task<IActionResult> GetRevenueByRange(string range)
        {
            var data = await _dashboardService.GetRevenueByRangeAsync(range);
            return Json(data);
        }

        // 🔹 Export Excel
        [HttpGet]
        public IActionResult ExportExcel()
        {
            var file = _dashboardService.ExportDashboardExcel();
            return File(
                file,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "Dashboard_Report.xlsx"
            );
        }

        // 🔹 Export PDF
        [HttpGet]
        public IActionResult ExportPdf()
        {
            var file = _dashboardService.ExportDashboardPdf();
            return File(file, "application/pdf", "Dashboard_Report.pdf");
        }

        [HttpGet]
        public async Task<IActionResult> GetRevenueTrend(string range)
        {
            var data = await _dashboardService.GetRevenueTrendAsync(range);
            return Json(data.Select(x => new {
                month = x.Month,
                amount = x.Amount
            }));
        }

        [HttpGet]
        public async Task<IActionResult> GetTopSellingBooks()
        {
            var data = await _dashboardService.GetTopSellingBooksAsync();
            return Json(data);
        }
    }
}
