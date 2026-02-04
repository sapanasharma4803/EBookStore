using EBookStore.Web.DTOs;

namespace EBookStore.Web.Service.Interfaces
{
    public interface ISupportService
    {
        Task<UserSupportDto?> GetByIdAsync(int id);
        Task UpdateAsync(UserSupportDto userSupport);
        Task DeleteAsync(int id);

        Task<(List<UserSupportDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
