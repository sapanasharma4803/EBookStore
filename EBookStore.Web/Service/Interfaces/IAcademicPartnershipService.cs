using EBookStore.Web.DTOs;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IAcademicPartnershipService
    {
        Task<AcademicPartnerDto?> GetByIdAsync(int id);        
        Task UpdateAsync(AcademicPartnerDto academicPartner);
        Task DeleteAsync(int id);

        Task<(List<AcademicPartnerDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
