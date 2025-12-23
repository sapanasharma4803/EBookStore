using EBookStore.Web.Data;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;
using System;

namespace EBookStore.Web.Service
{
    public class CategoryService : ICategoryService
    {
        private readonly MyDBContext _context;

        public CategoryService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<Category?> GetByIdAsync(int id)
            => await _context.Categories.FindAsync(id);

        public async Task AddAsync(Category category)
        {
            _context.Categories.Add(category);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(Category category)
        {
            _context.Categories.Update(category);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.Categories.FindAsync(id);
            if (data != null)
            {
                _context.Categories.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<Category> Items, int Total)> SearchAsync(
            string? search,
            bool? isActive,
            int page,
            int pageSize)
        {
            var query = _context.Categories.AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(x => x.Name.Contains(search));

            if (isActive.HasValue)
                query = query.Where(x => x.IsActive == isActive.Value);

            int total = await query.CountAsync();

            var items = await query
                .OrderBy(x => x.Name)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, total);
        }
    }
}
