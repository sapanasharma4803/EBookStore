using EBookStore.Web.DTOs;

namespace EBookStore.Web.Service.Interfaces
{
    public interface ILibrarylicensingService
    {
        Task<LibraryLicenseDto?> GetByIdAsync(int id);
        Task UpdateAsync(LibraryLicenseDto libraryLicense);
        Task DeleteAsync(int id);

        Task<(List<LibraryLicenseDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
