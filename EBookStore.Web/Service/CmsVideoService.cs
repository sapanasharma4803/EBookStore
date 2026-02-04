using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Models.Enum;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class CmsVideoService : ICmsVideoService
    {
        private readonly MyDBContext _context;

        public CmsVideoService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<cms_video_pages?> GetByIdAsync(int id)
        {
            return await _context.cms_video_pages
                        .Include(p => p.cms_videos)
                        .FirstOrDefaultAsync(p => p.video_page_id == id);
        }

        public async Task<bool> ExistsAsync(string name, int excludeId)
        {
            return await _context.cms_video_pages
                .AnyAsync(x =>
                    x.slug.ToLower() == name.ToLower() &&
                    x.video_page_id != excludeId);
        }

        public async Task AddAsync(cms_video_pages cms_video_pages)
        {
            _context.cms_video_pages.Add(cms_video_pages);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(cms_video_pages model)
        {
            var page = await _context.cms_video_pages
                .Include(x => x.cms_videos)
                .FirstAsync(x => x.video_page_id == model.video_page_id);

            /* ===== UPDATE PAGE ===== */
            page.slug = model.slug;
            page.title = model.title;

            if (!string.IsNullOrEmpty(model.banner_image))
                page.banner_image = model.banner_image;

            /* ===== SYNC VIDEOS ===== */

            // Incoming IDs
            var incomingIds = model.cms_videos
                .Where(v => v.video_id > 0)
                .Select(v => v.video_id)
                .ToList();

            // 1️⃣ DELETE removed videos
            var deleted = page.cms_videos
                .Where(v => !incomingIds.Contains(v.video_id))
                .ToList();

            _context.cms_videos.RemoveRange(deleted);

            // 2️⃣ UPDATE existing videos
            foreach (var dbVideo in page.cms_videos)
            {
                var incoming = model.cms_videos
                    .FirstOrDefault(v => v.video_id == dbVideo.video_id);

                if (incoming != null)
                {
                    dbVideo.video_url = incoming.video_url;
                    dbVideo.video_title = incoming.video_title;
                    dbVideo.video_heading = incoming.video_heading;
                    dbVideo.video_details = incoming.video_details;
                }
            }

            // 3️⃣ ADD new videos
            var newVideos = model.cms_videos
                .Where(v => v.video_id == 0)
                .Select(v => new cms_videos
                {
                    video_url = v.video_url,
                    video_title = v.video_title,
                    video_heading = v.video_heading,
                    video_details = v.video_details
                });

            foreach (var v in newVideos)
                page.cms_videos.Add(v);

            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var data = await _context.cms_videos.FindAsync(id);
            if (data != null)
            {
                _context.cms_videos.Remove(data);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<cms_video_pages> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.cms_video_pages.AsQueryable();

            if (!string.IsNullOrEmpty(search))
            {
                query = query.Where(x => x.slug.Contains(search));
            }

            var total = await query.CountAsync();

            var data = await query
                .OrderBy(x => x.slug) // ✅ DB-safe
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var result = data.Select(p => new cms_video_pages
            {
                video_page_id = p.video_page_id,
                slug = p.slug,
                banner_image = p.banner_image,
                title = CmsVideoPageOptions.Pages
                            .First(x => x.Value == p.slug).Text
            })
            .OrderBy(x => x.title) // ✅ UI-side sorting
            .ToList();

            return (result, total);
        }
    }
}
