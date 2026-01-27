using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/recommendations")]
    [ApiController]
    public class RecommendationController : BaseApiController
    {
        readonly MyDBContext _context;
        private readonly IConfiguration _configuration;

        public RecommendationController(MyDBContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // GET: api/recommendations
        [HttpGet]
        public async Task<IActionResult> GetRecommendations()
        {
            var recommendations = await _context.recommendations
            .Include(r => r.RecommendedBookList)
            .Select(r => new BookListDto
            {
                Id = r.RecommendedBookList.Id,
                Title = r.RecommendedBookList.Title,
                Slug = r.RecommendedBookList.Slug,
                Author = r.RecommendedBookList.Author,
                Price = r.RecommendedBookList.Price,
                SalePrice = r.RecommendedBookList.SalePrice,
                CoverImage = r.RecommendedBookList.CoverImage,
                Rating = r.RecommendedBookList.Rating
            })
            .ToListAsync();
           
            if (recommendations == null)
                return NotFound(new { message = "Recommendations not found" });

            return Ok(recommendations);
        }
    }
}
