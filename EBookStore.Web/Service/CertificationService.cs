using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class CertificationService : ICertificationService
    {
        private readonly MyDBContext _context;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public CertificationService(MyDBContext context, IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _httpContextAccessor = httpContextAccessor;
        }

        public async Task<Certification?> GetByIdAsync(int id)
            => await _context.certifications.FindAsync(id);

        public async Task<bool> ExistsAsync(string name, int excludeId)
        {
            return await _context.certifications
                .AnyAsync(x =>
                    x.title.ToLower() == name.ToLower() &&
                    x.id != excludeId);
        }

        public async Task AddAsync(Certification certifications)
        {
            _context.certifications.Add(certifications);
            await _context.SaveChangesAsync();
        }

        public async Task SaveWithImagesAsync(Certification model,List<IFormFile> imageFiles)
        {
            if (model.id == 0)
            {
                _context.certifications.Add(model);
                await _context.SaveChangesAsync();
            }
            else
            {
                _context.certifications.Update(model);
                await _context.SaveChangesAsync();
            }

            string uploadPath = Path.Combine(
                Directory.GetCurrentDirectory(),
                "wwwroot/upload/certificate");

            if (!Directory.Exists(uploadPath))
                Directory.CreateDirectory(uploadPath);

            int fileIndex = 0;

            foreach (var img in model.certification_images)
            {
                if (fileIndex < imageFiles.Count && imageFiles[fileIndex] != null)
                {
                    var file = imageFiles[fileIndex];

                    string fileName = Guid.NewGuid() + Path.GetExtension(file.FileName);
                    string fullPath = Path.Combine(uploadPath, fileName);

                    using (var stream = new FileStream(fullPath, FileMode.Create))
                    {
                        await file.CopyToAsync(stream);
                    }

                    //Build full hosting URL
                    var request = _httpContextAccessor.HttpContext!.Request;
                    var baseUrl = $"{request.Scheme}://{request.Host}";
                    img.image_url = $"{baseUrl}/upload/certificate/{fileName}";
                    img.certification_id = model.id;
                }

                fileIndex++;
            }

            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(Certification model)
        {
            var cert = await _context.certifications
                .Include(x => x.certification_images)
                .FirstOrDefaultAsync(x => x.id == model.id);

            cert.title = model.title;
            cert.description = model.description;
            cert.banner_image = model.banner_image;
            cert.is_active = model.is_active;

            // Remove deleted images
            var removedImages = cert.certification_images
                .Where(x => !model.certification_images.Any(m => m.id == x.id))
                .ToList();
            _context.certification_images.RemoveRange(removedImages);

            // Add / Update images
            foreach (var img in model.certification_images)
            {
                if (img.id == 0)
                    cert.certification_images.Add(img);
                else
                {
                    var existing = cert.certification_images.First(x => x.id == img.id);
                    existing.image_url = img.image_url;
                    existing.display_order = img.display_order;
                    existing.is_active = img.is_active;
                }
            }

            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.certifications.FindAsync(id);
            if (data != null)
            {
                _context.certifications.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<Certification> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.certifications.AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(x => x.title.Contains(search));

            int total = await query.CountAsync();

            var items = await query
                .OrderBy(x => x.title)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, total);
        }
    }
}
