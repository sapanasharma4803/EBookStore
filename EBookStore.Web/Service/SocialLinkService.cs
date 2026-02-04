using EBookStore.Web.Data;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class SocialLinkService : ISocialLinkService
    {
        private readonly MyDBContext _context;

        public SocialLinkService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<SocialLink?> GetByIdAsync(int id)
            => await _context.SocialLinks.FindAsync(id);

        public async Task<bool> ExistsNameAsync(string name, int id = 0)
        {
            return await _context.SocialLinks
                .AnyAsync(x =>x.Name.ToLower() == name.ToLower() && x.Id != id);
        }

        public async Task<bool> ExistsUrlAsync(string url, int id = 0)
        {
            return await _context.SocialLinks
                .AnyAsync(x => x.Url.ToLower() == url.ToLower() && x.Id != id);
        }

        public async Task AddAsync(SocialLink socialLink)
        {
            _context.SocialLinks.Add(socialLink);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(SocialLink socialLink)
        {
            _context.SocialLinks.Update(socialLink);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.SocialLinks.FindAsync(id);
            if (data != null)
            {
                _context.SocialLinks.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<SocialLink> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.SocialLinks.AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(x => x.Name.Contains(search));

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
