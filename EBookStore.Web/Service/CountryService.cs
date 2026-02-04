using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class CountryService : ICountryService
    {
        private readonly MyDBContext _context;

        public CountryService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<Country?> GetByIdAsync(int id)
            => await _context.Countries.FindAsync(id);

        public async Task UpdateAsync(Country country)
        {
            _context.Countries.Update(country);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.Countries.FindAsync(id);
            if (data != null)
            {
                _context.Countries.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<Country> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.Countries.AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(x => x.CountryName.Contains(search));

            int total = await query.CountAsync();

            var items = await query
                .OrderBy(x => x.CountryName)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, total);
        }
    }
}
