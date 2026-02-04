using EBookStore.Web.DTOs;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IDashboardService
    {
        Task<DashboardViewModel> GetDashboardAsync(DashboardFilterType filter);
        Task<List<RevenueChartDto>> GetRevenueByRangeAsync(string range);
        Task<List<RevenueChartDto>> GetRevenueTrendAsync(string range);
        Task<List<TopBookDto>> GetTopSellingBooksAsync();
        byte[] ExportDashboardExcel();
        byte[] ExportDashboardPdf();
    }
}
