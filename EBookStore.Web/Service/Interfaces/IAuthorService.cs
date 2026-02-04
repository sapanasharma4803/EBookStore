using EBookStore.Web.DTOs;
using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IAuthorService
    {
        Task<Author?> GetByIdAsync(int id);
        Task<bool> ExistsAsync(string name, int excludeId);
        Task AddAsync(Author author);
        Task UpdateAsync(Author author);
        Task DeleteAsync(int id);

        Task<(List<Author> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
