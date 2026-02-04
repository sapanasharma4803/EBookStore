using EBookStore.Web.DTOs;

namespace EBookStore.Web.Service.Interfaces
{
    public interface ISalesReportService
    {
        Task<(List<SalesReportDto> Items, int Total)> SearchAsync(
            DateTime? fromDate,
            DateTime? toDate,
            string? orderStatus,
            string? paymentMethod,
            string? customer,
            int page,
            int pageSize);
    }
}
