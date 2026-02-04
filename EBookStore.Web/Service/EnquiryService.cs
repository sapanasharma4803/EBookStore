using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class EnquiryService : IEnquiryService
    {
        private readonly MyDBContext _context;

        public EnquiryService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<ContactEnquiryDto?> GetByIdAsync(int id)
            => await _context.contact_inquiry.FindAsync(id);

        public async Task UpdateAsync(ContactEnquiryDto enquiry)
        {
            _context.contact_inquiry.Update(enquiry);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.contact_inquiry.FindAsync(id);
            if (data != null)
            {
                _context.contact_inquiry.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<ContactEnquiryDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.contact_inquiry.AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(x => x.FullName.Contains(search));

            int total = await query.CountAsync();

            var items = await query
                .OrderBy(x => x.FullName)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, total);
        }
    }
}
