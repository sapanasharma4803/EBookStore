using EBookStore.Web.DTOs;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IEnquiryService
    {
        Task<ContactEnquiryDto?> GetByIdAsync(int id);
        Task UpdateAsync(ContactEnquiryDto contactEnquiry);
        Task DeleteAsync(int id);

        Task<(List<ContactEnquiryDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
    }
}
