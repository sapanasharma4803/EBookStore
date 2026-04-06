using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class BookTemplateService : IBookTemplateService
    {
        private readonly MyDBContext _context;

        public BookTemplateService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<BookTemplate?> GetByIdAsync(int id)
        {
            return await _context.BookTemplates
                .Include(x => x.TemplateFormatCategory)
                .FirstOrDefaultAsync(x => x.Id == id);
        }

        public async Task AddAsync(BookTemplate model)
        {
            _context.BookTemplates.Add(model);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(BookTemplate model)
        {
            _context.BookTemplates.Update(model);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.BookTemplates.FindAsync(id);
            if (data != null)
            {
                _context.BookTemplates.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<BookTemplateListDto>, int)> SearchAsync(
            string? search,
            int page,
            int pageSize,
            bool? isActive = null)
        {
            var query = _context.BookTemplates
                .Include(x => x.TemplateFormatCategory)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                query = query.Where(x =>
                    x.Name.Contains(search) ||
                    (x.TemplateFormatCategory != null &&
                     x.TemplateFormatCategory.Name!.Contains(search)));
            }

            if (isActive.HasValue)
                query = query.Where(x => x.IsActive == isActive);

            int total = await query.CountAsync();

            var items = await query
                .OrderBy(x => x.Name)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(x => new BookTemplateListDto
                {
                    Id = x.Id,
                    Name = x.Name,
                    TemplateFormat = x.TemplateFormatCategory != null
                        ? x.TemplateFormatCategory.Name!
                        : "",
                    IsActive = x.IsActive
                })
                .ToListAsync();

            return (items, total);
        }

        public async Task<bool> ExistsNameAsync(string name, int id = 0)
        {
            return await _context.BookTemplates
                .AnyAsync(x => x.Name == name && x.Id != id);
        }
    }
}
