using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class RequestquoteService : IRequestquoteService
    {
        private readonly MyDBContext _context;

        public RequestquoteService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<RequestQuoteDto?> GetByIdAsync(int id)
            => await _context.request_quote.FindAsync(id);

        public async Task UpdateAsync(RequestQuoteDto requestQuote)
        {
            _context.request_quote.Update(requestQuote);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.request_quote.FindAsync(id);
            if (data != null)
            {
                _context.request_quote.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<RequestQuoteDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.request_quote.AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(x => x.FullName.Contains(search));

            int total = await query.CountAsync();

            var items = await query
                .OrderBy(x => x.FullName)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, total);
        }
    }
}
