using EBookStore.Web.DTOs;
using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IBookService
    {
        Task<BookDto?> GetByIdAsync(int id);
        Task AddAsync(BookDto dto);
        Task UpdateAsync(BookDto dto);
        Task DeleteAsync(int id);

        Task<bool> ExistsAsync(string title, int excludeId);

        Task<(List<BookDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);

        Task<List<CategoryTreeDto>> GetCategoryTreeAsync();
        Task<List<KeyValuePair<int, string>>> GetCategoryDropdownAsync();
        Task<List<KeyValuePair<int, string>>> GetAuthorDropdownAsync();

        Task UploadBookImagesAsync(int bookId, List<IFormFile> images);
        Task UpdateBannerAsync(int bookId, string bannerUrl);

        Task SaveBookStatesAsync(int bookId, List<BookStateDto> states);
        Task UploadBookStateImageAsync(
            int bookId,
            int stateId,
            int? districtId,
            IFormFile image);
        Task UpdateBookStateImage(
            int bookId,
            int stateId,
            int? districtId,
            string imageUrl);
        Task RemoveBookStateAsync(int id);

        Task<List<States>> GetActiveStatesAsync();
        Task<List<District>> GetActiveDistrictsAsync(int StateId);
    }
}
