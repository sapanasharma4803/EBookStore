using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class SupportService : ISupportService
    {
        private readonly MyDBContext _context;

        public SupportService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<UserSupportDto?> GetByIdAsync(int id)
            => await _context.user_support.FindAsync(id);

        public async Task UpdateAsync(UserSupportDto userSupport)
        {
            _context.user_support.Update(userSupport);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.user_support.FindAsync(id);
            if (data != null)
            {
                _context.user_support.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<UserSupportDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.user_support.AsQueryable();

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
