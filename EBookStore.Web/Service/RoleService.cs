using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class RoleService : IRoleService
    {
        private readonly MyDBContext _context;

        public RoleService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<Role?> GetByIdAsync(int id)
            => await _context.Roles.FindAsync(id);

        public async Task<bool> ExistsAsync(string name, int excludeId)
        {
            return await _context.Roles
                .AnyAsync(x =>
                    x.Name.ToLower() == name.ToLower() &&
                    x.Id != excludeId);
        }

        public async Task AddAsync(Role role)
        {
            _context.Roles.Add(role);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(Role role)
        {
            _context.Roles.Update(role);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.Roles.FindAsync(id);
            if (data != null)
            {
                _context.Roles.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<Role> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.Roles.AsQueryable();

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
