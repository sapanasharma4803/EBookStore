using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface ISocialLinkService
    {
        Task<SocialLink> GetByIdAsync(int id);
        Task AddAsync(SocialLink socialLink);
        Task UpdateAsync(SocialLink socialLink);
        Task DeleteAsync(int id);
        Task<bool> ExistsNameAsync(string name, int id = 0);
        Task<bool> ExistsUrlAsync(string name, int id = 0);

        Task<(List<SocialLink> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
