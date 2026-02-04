using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class AuthorService : IAuthorService
    {
        private readonly MyDBContext _context;

        public AuthorService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<Author?> GetByIdAsync(int id)
            => await _context.authors.FindAsync(id);

        public async Task<bool> ExistsAsync(string name, int excludeId)
        {
            return await _context.authors
                .AnyAsync(x =>
                    x.name.ToLower() == name.ToLower() &&
                    x.id != excludeId);
        }

        public async Task AddAsync(Author author)
        {
            _context.authors.Add(author);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(Author author)
        {
            _context.authors.Update(author);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.authors.FindAsync(id);
            if (data != null)
            {
                _context.authors.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<Author> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.authors.AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(x => x.name.Contains(search));

            int total = await query.CountAsync();

            var items = await query
                .OrderBy(x => x.name)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, total);
        }
    }
}
