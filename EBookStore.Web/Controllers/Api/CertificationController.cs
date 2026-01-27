using EBookStore.Web.Base;
using EBookStore.Web.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/certifications")]
    [ApiController]
    public class CertificationController : BaseApiController
    {
        readonly MyDBContext _context;
        private readonly IConfiguration _configuration;

        public CertificationController(MyDBContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // GET: api/certifications
        [HttpGet]
        public async Task<IActionResult> GetCertifications()
        {
            var page = await _context.certifications
            //.Where(c => c.is_active == 1)
            .Select(c => new
            {
                c.id,
                c.title,
                c.description,
                c.banner_image,
                certification_images = c.certification_images.Select(ci => new
                {
                    ci.id,
                    ci.image_url
                }).ToList()
            })
            .FirstOrDefaultAsync();

            if (page == null)
                return NotFound(new { message = "Certification page not found" });

            return Ok(page);
        }
    }
}
