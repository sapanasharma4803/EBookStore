using EBookStore.Web.Data;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class AdminUserService : IAdminUserService
    {
        private readonly MyDBContext _context;

        public AdminUserService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<AdminUser?> GetByIdAsync(int id)
        {
            return await _context.adminUser
                .Include(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role) // eager load Role
                .FirstOrDefaultAsync(u => u.Id == id);
        }

        public async Task<bool> ExistsAsync(string email, int excludeId)
        {
            return await _context.adminUser
                .AnyAsync(u => u.Email.ToLower() == email.ToLower() && u.Id != excludeId);
        }

        public async Task AddAsync(AdminUser user)
        {
            _context.adminUser.Add(user);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(AdminUser user)
        {
            _context.adminUser.Update(user);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var user = await _context.adminUser.FindAsync(id);
            if (user != null)
            {
                _context.adminUser.Remove(user);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<AdminUser> Items, int Total)> SearchAsync(string? search, int page, int pageSize)
        {
            var query = _context.adminUser
                        .Include(u => u.UserRoles)
                        .ThenInclude(ur => ur.Role)
                        .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                query = query.Where(u => u.FullName.Contains(search)
                                      || u.Email.Contains(search)
                                      || u.Mobile.Contains(search));
            }

            int total = await query.CountAsync();

            var items = await query
                .OrderBy(u => u.FullName)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(u => new AdminUser
                {
                    Id = u.Id,
                    FullName = u.FullName,
                    Email = u.Email,
                    Mobile = u.Mobile,
                    IsActive = u.IsActive,
                    ProfileImage = u.ProfileImage,

                    // ✅ Get first role for single-selection dropdown
                    UserRoleId = u.UserRoles.Select(ur => ur.RoleId).FirstOrDefault()
                })
                .ToListAsync();

            return (items, total);
        }
        public async Task<List<Role>> GetAllActiveAsync()
        {
            return await _context.Roles                        
                        .Select(r => new Role
                        {
                            Id = r.Id,
                            Name = r.Name ?? ""
                        })
                        .OrderBy(r => r.Name)
                        .ToListAsync();
        }
    }
}
