using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class AcademicPartnershipService : IAcademicPartnershipService
    {
        private readonly MyDBContext _context;

        public AcademicPartnershipService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<AcademicPartnerDto?> GetByIdAsync(int id)
            => await _context.academic_partnership.FindAsync(id);

        public async Task UpdateAsync(AcademicPartnerDto category)
        {
            _context.academic_partnership.Update(category);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.academic_partnership.FindAsync(id);
            if (data != null)
            {
                _context.academic_partnership.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<AcademicPartnerDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.academic_partnership.AsQueryable();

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
