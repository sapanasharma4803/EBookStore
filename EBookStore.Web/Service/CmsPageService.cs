using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class CmsPageService : ICmsPageService
    {
        private readonly MyDBContext _context;

        public CmsPageService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<cms_pages?> GetByIdAsync(int id)
            => await _context.CmsPages.FindAsync(id);

        public async Task<bool> ExistsAsync(string name, int excludeId)
        {
            return await _context.CmsPages
                .AnyAsync(x =>
                    x.Title.ToLower() == name.ToLower() &&
                    x.PageId != excludeId);
        }

        public async Task<int> AddAsync(cms_pages page)
        {
            _context.CmsPages.Add(page);
            await _context.SaveChangesAsync();
            return page.PageId; // EF Core sets ID after SaveChangesAsync
        }

        public async Task UpdateAsync(cms_pages cms_pages)
        {
            _context.CmsPages.Update(cms_pages);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.CmsPages.FindAsync(id);
            if (data != null)
            {
                _context.CmsPages.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<cms_pages> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.CmsPages.AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(x => x.Title.Contains(search));

            int total = await query.CountAsync();

            var items = await query
                .OrderBy(x => x.Title)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, total);
        }
    }
}
