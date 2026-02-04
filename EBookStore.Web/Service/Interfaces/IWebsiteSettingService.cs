using EBookStore.Web.DTOs;
using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IWebsiteSettingService
    {
        Task<WebsiteSettings?> GetByIdAsync(int id);
        Task AddAsync(WebsiteSettings websiteSettings);
        Task UpdateAsync(WebsiteSettings websiteSettings);
        Task DeleteAsync(int id);

        Task<(List<WebsiteSettings> Items, int Total)> SearchAsync(           
            int page,
            int pageSize);
    }
}
