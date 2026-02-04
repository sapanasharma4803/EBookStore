using EBookStore.Web.DTOs;

namespace EBookStore.Web.Service.Interfaces
{
    public interface ICustomerReportService
    {
        Task<(List<CustomerReportDto> Items, int Total)> SearchAsync(
        DateTime? fromDate,
        DateTime? toDate,
        string? status,
        string? search,
        int page,
        int pageSize);

        Task<List<CustomerReportDto>> ExportAsync(
            DateTime? fromDate, DateTime? toDate,
            string? status, string? search);
    }
}
