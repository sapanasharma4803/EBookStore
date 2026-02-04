using EBookStore.Web.DTOs;
using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IStateService
    {
        Task<States> GetByIdAsync(int id);
        Task UpdateAsync(States states);
        Task DeleteAsync(int id);

        Task<(List<States> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);

        Task UpdateStateImageAsync(int stateId, IFormFile image);
    }
}
