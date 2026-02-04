using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class BulkOrderService : IBulkOrderService
    {
        private readonly MyDBContext _context;

        public BulkOrderService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<BulkOrderDto?> GetByIdAsync(int id)
            => await _context.bulk_orders.FindAsync(id);

        public async Task UpdateAsync(BulkOrderDto bulkOrder)
        {
            _context.bulk_orders.Update(bulkOrder);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.bulk_orders.FindAsync(id);
            if (data != null)
            {
                _context.bulk_orders.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<BulkOrderDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.bulk_orders.AsQueryable();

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
