using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/faqs")]
    [ApiController]
    public class FaqController : BaseApiController
    {
        readonly MyDBContext _context;
        private readonly IConfiguration _configuration;

        public FaqController(MyDBContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // GET: api/faqs
        [HttpGet]
        public async Task<IActionResult> GetFaqs()
        {
            var result = await _context.faqs
                .Where(f => f.IsActive == 1)
                .Select(f => new FaqDto
                {
                    Id = f.Id,
                    Question = f.Question,
                    Answer = f.Answer,
                    IsActive = f.IsActive
                })
                .ToListAsync();

            if (!result.Any())
                return NotFound(new { message = "Faq not found" });

            return Ok(result);
        }
    }
}
