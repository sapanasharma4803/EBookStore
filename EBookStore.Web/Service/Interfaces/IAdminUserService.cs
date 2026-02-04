using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IAdminUserService
    {
        Task<AdminUser?> GetByIdAsync(int id);
        Task<bool> ExistsAsync(string email, int excludeId);
        Task AddAsync(AdminUser user);
        Task UpdateAsync(AdminUser user);
        Task DeleteAsync(int id);
        Task<(List<AdminUser> Items, int Total)> SearchAsync(string? search, int page, int pageSize);
        Task<List<Role>> GetAllActiveAsync();
    }
}
