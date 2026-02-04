using EBookStore.Web.Data;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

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
        {
            var c = await _context.category
                .Include(x => x.ParentCategory)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (c == null) return null;

            c.Slug ??= "";
            c.Category_Image ??= "";
            c.Banner_Image ??= "";
            c.CategoryType ??= "";

            return c;
        }

        public async Task AddAsync(Category category)
        {
            _context.category.Add(category);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(Category category)
        {
            _context.category.Update(category);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.category.FindAsync(id);
            if (data != null)
            {
                _context.category.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<CategoryListDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize,
            bool? isActive = null)
        {
            var query = _context.category
                .Include(x => x.ParentCategory)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();

                query = query.Where(x =>
                    (x.Name != null &&
                        EF.Functions.Like(x.Name, $"%{search}%")) ||

                    (x.ParentCategory != null &&
                        x.ParentCategory.Name != null &&
                        EF.Functions.Like(x.ParentCategory.Name, $"%{search}%")) ||

                    (x.CategoryType != null &&
                        EF.Functions.Like(x.CategoryType, $"%{search}%"))
                );
            }

            if (isActive.HasValue)
                query = query.Where(x => x.IsActive == isActive.Value);

            int total = await query.CountAsync();

            var items = await query   // ✅ USE SAME QUERY
                .OrderBy(c => c.ParentCategoryId)
                .ThenBy(c => c.Name)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(c => new CategoryListDto
                {
                    Id = c.Id,
                    Name = c.Name ?? "",
                    CategoryType = c.CategoryType ?? "",
                    ParentName = c.ParentCategory != null ? c.ParentCategory.Name : "",
                    CategoryImage = c.Category_Image ?? "",
                    IsActive = c.IsActive
                })
                .ToListAsync();

            return (items, total);
        }

        public async Task<bool> ExistsNameAsync(string name, int id = 0)
        {
            return await _context.category.AnyAsync(c => c.Name == name && c.Id != id);
        }

        public async Task<List<Category>> GetAllActiveAsync()
        {
            return await _context.category
                        .Where(c => c.IsActive && c.ParentCategoryId == null)
                        .Select(c => new Category
                        {
                            Id = c.Id,
                            Name = c.Name ?? ""
                        })
                        .OrderBy(c => c.Name)
                        .ToListAsync();
        }
    }
}
