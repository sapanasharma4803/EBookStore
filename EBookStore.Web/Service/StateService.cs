using DocumentFormat.OpenXml.Office2016.Excel;
using DocumentFormat.OpenXml.Spreadsheet;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class StateService : IStateService
    {
        private readonly MyDBContext _context;
        private readonly IWebHostEnvironment _env;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public StateService(
            MyDBContext context, 
            IWebHostEnvironment env,
            IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _env = env;
            _httpContextAccessor = httpContextAccessor;
        }

        public async Task<States?> GetByIdAsync(int id)
            => await _context.States.FindAsync(id);

        public async Task UpdateAsync(States states)
        {
            _context.States.Update(states);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.States.FindAsync(id);
            if (data != null)
            {
                _context.States.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<States> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.States.AsQueryable();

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

        public async Task UpdateStateImageAsync(int id, IFormFile image)
        {
            var state = await _context.States.FirstOrDefaultAsync(x => x.Id == id);
            if (state == null)
                throw new Exception("State not found");

            var uploadPath = Path.Combine(_env.WebRootPath, "upload", "state");
            Directory.CreateDirectory(uploadPath);

            // Delete old image safely
            if (!string.IsNullOrEmpty(state.StateMap))
            {
                var oldPath = Path.Combine(_env.WebRootPath, state.StateMap.TrimStart('/'));
                try
                {
                    if (File.Exists(oldPath))
                        File.Delete(oldPath);
                }
                catch { }
            }

            var ext = Path.GetExtension(image.FileName).ToLower();
            if (ext != ".svg" && ext != ".png" && ext != ".jpg" && ext != ".jpeg")
                throw new Exception("Invalid file type");

            var fileName = Guid.NewGuid() + ext;
            var filePath = Path.Combine(uploadPath, fileName);

            using var stream = new FileStream(filePath, FileMode.Create);
            await image.CopyToAsync(stream);

            //Build full hosting URL
            var request = _httpContextAccessor.HttpContext!.Request;
            var baseUrl = $"{request.Scheme}://{request.Host}";
            state.StateMap = $"{baseUrl}/uploads/state/{fileName}";
            await _context.SaveChangesAsync();
        }
    }
}
