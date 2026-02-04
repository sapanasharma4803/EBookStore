using EBookStore.Web.DTOs;
using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface ICmsPageService
    {
        Task<cms_pages> GetByIdAsync(int id);
        Task<int> AddAsync(cms_pages page);
        Task UpdateAsync(cms_pages cms_Pages);
        Task DeleteAsync(int id);
        Task<bool> ExistsAsync(string name, int excludeId);

        Task<(List<cms_pages> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
