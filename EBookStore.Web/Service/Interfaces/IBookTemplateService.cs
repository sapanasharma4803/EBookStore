using EBookStore.Web.DTOs;
using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IBookTemplateService
    {
        Task<BookTemplate?> GetByIdAsync(int id);
        Task AddAsync(BookTemplate model);
        Task UpdateAsync(BookTemplate model);
        Task DeleteAsync(int id);

        Task<(List<BookTemplateListDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize,
            bool? isActive = null
        );

        Task<bool> ExistsNameAsync(string name, int id = 0);
    }
}
