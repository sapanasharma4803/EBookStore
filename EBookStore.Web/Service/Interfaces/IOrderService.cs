using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Models.Enum;
using System.Threading.Tasks;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IOrderService
    {
        Task<Orders> GetByIdAsync(int id);        
        Task UpdateAsync(Orders orders);
        Task DeleteAsync(int id);
        Task UpdateStatusAsync(int orderId, OrderStatus status);

        Task<(List<Orders> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
