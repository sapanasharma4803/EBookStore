using EBookStore.Web.DTOs;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IRequestquoteService
    {
        Task<RequestQuoteDto?> GetByIdAsync(int id);
        Task UpdateAsync(RequestQuoteDto requestQuote);
        Task DeleteAsync(int id);

        Task<(List<RequestQuoteDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
