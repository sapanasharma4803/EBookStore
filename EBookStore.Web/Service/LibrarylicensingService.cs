using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class LibrarylicensingService : ILibrarylicensingService
    {
        private readonly MyDBContext _context;

        public LibrarylicensingService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<LibraryLicenseDto?> GetByIdAsync(int id)
            => await _context.library_licensing.FindAsync(id);

        public async Task UpdateAsync(LibraryLicenseDto libraryLicense)
        {
            _context.library_licensing.Update(libraryLicense);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.library_licensing.FindAsync(id);
            if (data != null)
            {
                _context.library_licensing.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<LibraryLicenseDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.library_licensing.AsQueryable();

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
