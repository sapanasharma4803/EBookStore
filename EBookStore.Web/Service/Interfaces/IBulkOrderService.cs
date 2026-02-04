using EBookStore.Web.DTOs;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IBulkOrderService
    {
        Task<BulkOrderDto?> GetByIdAsync(int id);
        Task UpdateAsync(BulkOrderDto bulkOrder);
        Task DeleteAsync(int id);

        Task<(List<BulkOrderDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
