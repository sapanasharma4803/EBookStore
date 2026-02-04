using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class FaqService : IFaqService
    {
        private readonly MyDBContext _context;

        public FaqService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<FaqDto?> GetByIdAsync(int id)
            => await _context.faqs.FindAsync(id);

        public async Task<bool> ExistsAsync(string name, int excludeId)
        {
            return await _context.faqs
                .AnyAsync(x =>
                    x.Question.ToLower() == name.ToLower() &&
                    x.Id != excludeId);
        }

        public async Task AddAsync(FaqDto faqs)
        {
            _context.faqs.Add(faqs);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(FaqDto faqs)
        {
            _context.faqs.Update(faqs);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.faqs.FindAsync(id);
            if (data != null)
            {
                _context.faqs.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<FaqDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.faqs.AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(x => x.Question.Contains(search));

            int total = await query.CountAsync();

            var items = await query
                .OrderBy(x => x.Question)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, total);
        }
    }
}
