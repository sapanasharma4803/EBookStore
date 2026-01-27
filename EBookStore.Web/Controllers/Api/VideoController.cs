using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/cmsvideopage")]
    [ApiController]
    public class VideoController : BaseApiController
    {
        private readonly MyDBContext _context;
        private readonly IConfiguration _configuration;

        public VideoController(MyDBContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // GET: api/cmsvideopages/{videourl}
        [HttpGet("{videourl}")]
        public async Task<IActionResult> GetVideoPageBySlug(string videourl)
        {
            var page = await _context.cms_video_pages
            .Where(p => p.slug == videourl)
            .Select(p => new
            {
                p.video_page_id,
                p.title,
                p.slug,
                p.banner_image,
                cms_videos = p.cms_videos.Select(v => new
                {
                    v.video_id,
                    v.video_url,
                    v.video_title,
                    v.video_heading,
                    v.video_details,
                    v.upload_date
                }).ToList()
            })
            .FirstOrDefaultAsync();

            if (page == null)
                return NotFound(new { message = "Video page not found" });

            return Ok(page);
        }
    }
}
