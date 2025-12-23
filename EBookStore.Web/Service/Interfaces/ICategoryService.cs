using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface ICategoryService
    {
        Task<Category?> GetByIdAsync(int id);
        Task AddAsync(Category category);
        Task UpdateAsync(Category category);
        Task DeleteAsync(int id);

        Task<(List<Category> Items, int Total)> SearchAsync(
            string? search,
            bool? isActive,
            int page,
            int pageSize);
    }
}
