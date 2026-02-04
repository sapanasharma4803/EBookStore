using EBookStore.Web.DTOs;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IBookPerformanceReportService
    {
        Task<(List<BookPerformanceReportDto> Items, int Total)> SearchAsync(
            string? category,
            string? author,
            string? publisher,
            DateTime? fromDate,
            DateTime? toDate,
            int page,
            int pageSize);
        Task<List<BookPerformanceReportDto>> ExportAsync(
            string? category, string? author, string? publisher,
            DateTime? fromDate, DateTime? toDate);
    }
}
