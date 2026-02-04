using EBookStore.Web.Data;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class CustomerService : ICustomerService
    {
        private readonly MyDBContext _context;

        public CustomerService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<Customer?> GetByIdAsync(int id)
            => await _context.Customers.FindAsync(id);

        public async Task UpdateAsync(Customer customer)
        {
            _context.Customers.Update(customer);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.Customers.FindAsync(id);
            if (data != null)
            {
                _context.Customers.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<Customer> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.Customers.AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(x => x.CustomerName.Contains(search));

            int total = await query.CountAsync();

            var items = await query
                .OrderBy(x => x.CustomerName)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, total);
        }
    }
}
