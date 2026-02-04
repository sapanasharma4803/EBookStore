using EBookStore.Web.DTOs;

namespace EBookStore.Web.Service.Interfaces
{
    public interface ILicensingReportService
    {
        Task<(List<LibraryLicenseDto> Items, int Total)> SearchAsync(
            string? licenseType,
            string? partner,
            string? status,
            DateTime? fromDate,
            DateTime? toDate,
            int page,
            int pageSize);

        Task<List<LibraryLicenseDto>> ExportAsync(
            string? licenseType, string? partner, string? status,
            DateTime? fromDate, DateTime? toDate);
    }
}
