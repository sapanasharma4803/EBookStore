using EBookStore.Web.DTOs;
using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface ICertificationService
    {
        Task<Certification?> GetByIdAsync(int id);
        Task<bool> ExistsAsync(string name, int excludeId);
        Task AddAsync(Certification certification);
        Task SaveWithImagesAsync(Certification model, List<IFormFile> imageFiles);
        Task UpdateAsync(Certification certification);
        Task DeleteAsync(int id);

        Task<(List<Certification> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
