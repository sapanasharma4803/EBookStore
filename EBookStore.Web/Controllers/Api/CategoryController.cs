using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Controllers.Api
{
    [ApiController]
    [Route("api/categories")]
    public class CategoryController : BaseApiController
    {
        private readonly MyDBContext _context;
        private readonly IConfiguration _configuration;

        public CategoryController(MyDBContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // GET: api/categories/{categoryurl}
        [HttpGet("{categoryurl}")]
        public async Task<IActionResult> GetCategoryBySlug(string categoryurl)
        {
            var category = await _context.category
                           .Where(c => c.Slug == categoryurl && c.IsActive)
                           .Select(c => new
                           {
                               c.Id,
                               c.Name,
                               c.Slug,
                               c.Category_Description,
                               c.Category_Image,
                               c.Banner_Image,                               
                               subCategories = c.Children
                                   .Where(sc => sc.IsActive)
                                   .Select(sc => new
                                   {
                                       sc.Id,
                                       sc.Name,
                                       sc.Slug,
                                       sc.Category_Description,
                                       sc.Category_Image,
                                       sc.SlugType,
                                   })
                                   .ToList()
                           })
                           .FirstOrDefaultAsync();

            if (category == null)
                return NotFound(new { message = "Category not found" });

            return Ok(category);
        }
    }
}
