using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class WebsiteSettingService : IWebsiteSettingService
    {
        private readonly MyDBContext _context;

        public WebsiteSettingService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<WebsiteSettings?> GetByIdAsync(int id)
            => await _context.WebsiteSettings.FindAsync(id);

        public async Task AddAsync(WebsiteSettings WebsiteSettings)
        {
            _context.WebsiteSettings.Add(WebsiteSettings);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(WebsiteSettings WebsiteSettings)
        {
            _context.WebsiteSettings.Update(WebsiteSettings);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.WebsiteSettings.FindAsync(id);
            if (data != null)
            {
                _context.WebsiteSettings.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<WebsiteSettings> Items, int Total)> SearchAsync(            
            int page,
            int pageSize)
        {
            var query = _context.WebsiteSettings.AsQueryable();
            int total = await query.CountAsync();

            var items = await query
                .OrderBy(x => x.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, total);
        }
    }
}
