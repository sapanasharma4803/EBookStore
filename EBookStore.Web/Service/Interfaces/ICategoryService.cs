using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface ICategoryService
    {
        Task<Category?> GetByIdAsync(int id);
        Task AddAsync(Category category);
        Task UpdateAsync(Category category);
        Task DeleteAsync(int id);
        Task<(List<CategoryListDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize,
            bool? isActive = null);
        Task<bool> ExistsNameAsync(string name, int id = 0);
        Task<List<Category>> GetAllActiveAsync();
    }
}
