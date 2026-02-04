using EBookStore.Web.DTOs;
using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface ICmsVideoService
    {
        Task<cms_video_pages> GetByIdAsync(int id);
        Task AddAsync(cms_video_pages video_Pages);
        Task UpdateAsync(cms_video_pages video_Pages);
        Task DeleteAsync(int id);
        Task<bool> ExistsAsync(string name, int excludeId);

        Task<(List<cms_video_pages> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
