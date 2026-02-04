using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Models.Enum;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class OrderService : IOrderService
    {
        private readonly MyDBContext _context;

        public OrderService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<Orders?> GetByIdAsync(int id)
        {
            return await _context.Orders
                .Include(o => o.items)
                .Include(ord=>ord.Customer)
                .FirstOrDefaultAsync(o => o.id == id);
        }

        public async Task UpdateAsync(Orders orders)
        {
            _context.Orders.Update(orders);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.Orders.FindAsync(id);
            if (data != null)
            {
                _context.Orders.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task UpdateStatusAsync(int id, OrderStatus status)
        {
            var order = await _context.Orders.FindAsync(id);
            if (order == null) return;

            order.status = status;
            await _context.SaveChangesAsync();
        }

        public async Task<(List<Orders> Items, int Total)> SearchAsync(
    string? search, int page, int pageSize)
        {
            var query = _context.Orders
                .Include(o => o.items)
                .Include(o => o.Customer)   // ✅ LOAD CUSTOMER
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                query = query.Where(x =>
                    x.id.ToString().Contains(search) ||
                    x.user_id.ToString().Contains(search) ||
                    (x.Customer.CustomerName != null &&
                     x.Customer.CustomerName.Contains(search))
                );
            }

            int total = await query.CountAsync();

            var items = await query
                .OrderByDescending(x => x.id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, total);
        }
    }
}
