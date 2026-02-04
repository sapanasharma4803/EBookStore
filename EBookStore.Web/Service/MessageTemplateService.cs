using EBookStore.Web.Data;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class MessageTemplateService : IMessageTemplateService
    {
        private readonly MyDBContext _context;

        public MessageTemplateService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<MessageTemplate?> GetByIdAsync(int id)
            => await _context.MessageTemplates.FindAsync(id);

        public async Task<bool> ExistsAsync(string name, int excludeId)
        {
            return await _context.MessageTemplates
                .AnyAsync(x =>
                    x.TemplateName.ToLower() == name.ToLower() &&
                    x.MessageTemplateId != excludeId);
        }

        public async Task AddAsync(MessageTemplate messageTemplate)
        {
            _context.MessageTemplates.Add(messageTemplate);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(MessageTemplate messageTemplate)
        {
            _context.MessageTemplates.Update(messageTemplate);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.MessageTemplates.FindAsync(id);
            if (data != null)
            {
                _context.MessageTemplates.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<MessageTemplate> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.MessageTemplates.AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(x => x.TemplateName.Contains(search));

            int total = await query.CountAsync();

            var items = await query
                .OrderBy(x => x.TemplateName)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, total);
        }
    }
}
