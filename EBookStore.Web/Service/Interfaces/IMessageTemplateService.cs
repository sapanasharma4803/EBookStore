using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IMessageTemplateService
    {
        Task<MessageTemplate> GetByIdAsync(int id);
        Task AddAsync(MessageTemplate messageTemplate);
        Task UpdateAsync(MessageTemplate messageTemplate);
        Task DeleteAsync(int id);
        Task<bool> ExistsAsync(string name, int excludeId);

        Task<(List<MessageTemplate> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
