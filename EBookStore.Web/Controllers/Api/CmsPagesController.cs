using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/cmspage")]
    [ApiController]
    public class CmsPagesController : BaseApiController
    {
        private readonly MyDBContext _context;
        private readonly IConfiguration _configuration;

        public CmsPagesController(MyDBContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // GET: api/cmspages
        [HttpGet]
        public async Task<IActionResult> GetPages()
        {
            return Ok(await _context.CmsPages.ToListAsync());
        }

        // GET: api/cmspages/{slug}
        [HttpGet("{slug}")]
        public async Task<IActionResult> GetBySlug(string slug)
        {
            var page = await _context.CmsPages.FirstOrDefaultAsync(x => x.Slug == slug);
            if (page == null) return NotFound();
            return Ok(page);
        }

        // POST: api/cmspages
        [HttpPost]
        public async Task<IActionResult> Create(cms_pages page)
        {
            _context.CmsPages.Add(page);
            await _context.SaveChangesAsync();
            return Ok(page);
        }

        // PUT: api/cmspages/{id}
        [HttpPut("{id}")]
        public async Task<IActionResult> Update(int id, cms_pages page)
        {
            if (id != page.PageId) return BadRequest();

            _context.Entry(page).State = EntityState.Modified;
            await _context.SaveChangesAsync();
            return NoContent();
        }

        // DELETE: api/cmspages/{id}
        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var page = await _context.CmsPages.FindAsync(id);
            if (page == null) return NotFound();

            _context.CmsPages.Remove(page);
            await _context.SaveChangesAsync();
            return NoContent();
        }
    }
}
