using EBookStore.Web.DTOs;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IFaqService
    {
        Task<FaqDto> GetByIdAsync(int id);
        Task AddAsync(FaqDto faqDto);
        Task UpdateAsync(FaqDto faqDto);
        Task DeleteAsync(int id);
        Task<bool> ExistsAsync(string name, int excludeId);

        Task<(List<FaqDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
