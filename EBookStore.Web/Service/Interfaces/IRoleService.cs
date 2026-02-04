using EBookStore.Web.DTOs;
using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IRoleService
    {
        Task<Role> GetByIdAsync(int id);
        Task AddAsync(Role role);
        Task UpdateAsync(Role role);
        Task DeleteAsync(int id);
        Task<bool> ExistsAsync(string name, int excludeId);

        Task<(List<Role> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
