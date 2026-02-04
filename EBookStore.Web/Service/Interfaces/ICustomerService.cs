using EBookStore.Web.DTOs;
using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface ICustomerService
    {
        Task<Customer> GetByIdAsync(int id);
        Task UpdateAsync(Customer customer);
        Task DeleteAsync(int id);

        Task<(List<Customer> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
