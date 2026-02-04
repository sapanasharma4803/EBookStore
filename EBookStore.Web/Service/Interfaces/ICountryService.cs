using EBookStore.Web.DTOs;
using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface ICountryService
    {
        Task<Country?> GetByIdAsync(int id);
        Task UpdateAsync(Country country);
        Task DeleteAsync(int id);

        Task<(List<Country> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
