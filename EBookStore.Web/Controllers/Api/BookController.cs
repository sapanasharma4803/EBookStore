using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/books")]
    [ApiController]
    public class BookController : BaseApiController
    {
        private readonly MyDBContext _context;
        private readonly IConfiguration _configuration;

        public BookController(MyDBContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // GET: api/books
        [HttpGet]
        public async Task<IActionResult> GetBooks(
                [FromQuery] string? categorySlug,
                [FromQuery] string? formatSlug,
                [FromQuery] string? stateSlug,
                [FromQuery] string? search,
                [FromQuery] int page = 1,
                [FromQuery] int pageSize = 20)
        {
            var query = _context.Books
                .AsNoTracking()
                .Where(b => b.IsActive)
                .AsQueryable();

            // 🔹 Genre
            if (!string.IsNullOrEmpty(categorySlug))
            {
                var categoryId = await _context.category
                    .Where(c => c.Slug == categorySlug)
                    .Select(c => c.Id)
                    .FirstOrDefaultAsync();

                query = query.Where(b =>
                    b.BookCategories.Any(bc => bc.CategoryId == categoryId));
            }

            // 🔹 Format
            if (!string.IsNullOrEmpty(formatSlug))
            {
                var formatId = await _context.category
                    .Where(c => c.Slug == formatSlug)
                    .Select(c => c.Id)
                    .FirstOrDefaultAsync();

                query = query.Where(b =>
                    b.BookCategories.Any(bc => bc.CategoryId == formatId));
            }

            // 🔹 State
            if (!string.IsNullOrEmpty(stateSlug))
            {
                var stateId = await _context.States
                    .Where(s => s.Name.Replace(" ", "-").ToLower() == stateSlug)
                    .Select(s => s.Id)
                    .FirstOrDefaultAsync();

                query = query.Where(b =>
                    _context.BookStates.Any(bs =>
                        bs.BookId == b.Id && bs.StateId == stateId));
            }

            // 🔹 Search
            if (!string.IsNullOrWhiteSpace(search))
            {
                query = query.Where(b =>
                    b.Title.Contains(search) ||
                    b.Author.name!.Contains(search) ||
                    b.ISBN!.Contains(search));
            }

            // 🔹 Pagination
            query = query
                .Skip((page - 1) * pageSize)
                .Take(pageSize);

            var books = await query.Select(b => new BookListDto
            {
                Id = b.Id,
                Title = b.Title,
                Slug = b.Slug,
                Author = b.Author.name,
                Rating = b.Rating,
                Price = b.Prices.Where(p => p.IsActive).Select(p => (decimal?)p.Price).FirstOrDefault(),
                SalePrice = b.Prices.Where(p => p.IsActive).Select(p => (decimal?)p.SalePrice).FirstOrDefault(),
                CoverImage = b.Images.Where(i => i.IsCover && i.IsActive).Select(i => i.ImageUrl).FirstOrDefault()
            }).ToListAsync();

            return Ok(books);
        }

        [HttpGet("states")]
        public async Task<IActionResult> GetStates()
        {
            var states = await _context.States
                .Where(s => s.IsActive)
                .Select(s => new States
                {
                    Id = s.Id,
                    Name = s.Name,
                    Slug = s.Name.Replace(" ", "-").ToLower(),
                    StateMap = s.StateMap,
                    BookCount = _context.BookStates.Count(bs => bs.StateId == s.Id)
                })
                .OrderBy(s => s.Name)
                .ToListAsync();

            return Ok(states);
        }

        // GET: api/books/{bookurl}
        [HttpGet("{bookurl}")]
        public async Task<IActionResult> GetBookDetail(string bookurl)
        {
            var book = await _context.Books
                .Include(b => b.Images)
                .Include(b => b.Prices)
                .Include(b => b.BookCategories)
                    .ThenInclude(bc => bc.Category)
                .Include(b => b.Tags)
                .Where(b => b.Slug == bookurl && b.IsActive)
                .Select(b => new BookDetailDto
                {
                    Id = b.Id,
                    SKU = b.SKU!,
                    Title = b.Title,
                    Description = b.Description,
                    Author = b.Author.name,
                    ISBN = b.ISBN,
                    Language = b.Language,
                    PageCount = b.PageCount,
                    Rating = b.Rating,
                    Slug = b.Slug,

                    Images = b.Images
                        .Where(i => i.IsActive)
                        .OrderBy(i => i.DisplayOrder)
                        .Select(i => new BookImageDto
                        {
                            ImageUrl = i.ImageUrl,
                            IsCover = i.IsCover,
                            DisplayOrder = i.DisplayOrder
                        }).ToList(),

                    Prices = b.Prices
                        .Where(p => p.IsActive)
                        .Select(p => new BookPriceDto
                        {
                            BookType = p.BookType!.Value,
                            Price = p.Price,
                            SalePrice = p.SalePrice,
                            Currency = p.Currency
                        }).ToList(),

                    Categories = b.BookCategories
                        .Select(c => c.Category.Name)
                        .ToList(),

                    Tags = b.Tags.Select(t => t.Name).ToList()
                })
                .FirstOrDefaultAsync();

            if (book == null) return NotFound();
            return Ok(book);
        }

        [HttpGet("{slug}/similar")]
        public async Task<IActionResult> GetSimilarBooks(string slug)
        {
            var book = await _context.Books
                .Include(b => b.BookCategories)
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.Slug == slug && b.IsActive);

            if (book == null)
                return NotFound();

            var categoryIds = book.BookCategories
                                  .Select(x => x.CategoryId)
                                  .ToList();

            var similarBooks = await _context.Books
                .AsNoTracking()
                .Where(b =>
                    b.Id != book.Id &&
                    b.IsActive &&
                    b.BookCategories.Any(c => categoryIds.Contains(c.CategoryId))
                )
                .Take(10)
                .Select(b => new BookListDto
                {
                    Id = b.Id,
                    Title = b.Title,
                    Slug = b.Slug,
                    Author = b.Author.name,
                    Rating = b.Rating,

                    // ✅ SAME LOGIC AS GetBooks
                    Price = b.Prices
                        .Where(p => p.IsActive)
                        .Select(p => (decimal?)p.Price)
                        .FirstOrDefault(),

                    SalePrice = b.Prices
                        .Where(p => p.IsActive)
                        .Select(p => (decimal?)p.SalePrice)
                        .FirstOrDefault(),

                    CoverImage = b.Images
                        .Where(i => i.IsCover && i.IsActive)
                        .Select(i => i.ImageUrl)
                        .FirstOrDefault()
                })
                .ToListAsync();

            return Ok(similarBooks);
        }

        [HttpGet("popular-authors")]
        public async Task<IActionResult> GetPopularAuthors([FromQuery] int limit = 8)
        {
            // Get top authors by number of books or average rating
            var popularAuthors = await _context.Books
                .AsNoTracking()
                .Where(b => b.IsActive)
                .GroupBy(b => b.Author.name)
                .Select(g => new
                {
                    Author = g.Key,
                    TotalBooks = g.Count(),
                    AvgRating = g.Average(b => b.Rating)
                })
                .OrderByDescending(a => a.TotalBooks)
                .ThenByDescending(a => a.AvgRating)
                .Take(limit)
                .ToListAsync();

            // Fetch one book per author to display as a card
            var books = new List<BookListDto>();

            foreach (var author in popularAuthors)
            {
                var book = await _context.Books
                    .Where(b => b.IsActive && b.Author.name == author.Author)
                    .Select(b => new BookListDto
                    {
                        Id = b.Id,
                        Title = b.Title,
                        Slug = b.Slug,
                        Author = b.Author.name,
                        Rating = b.Rating,
                        Price = b.Prices.Where(p => p.IsActive).Select(p => (decimal?)p.Price).FirstOrDefault(),
                        SalePrice = b.Prices.Where(p => p.IsActive).Select(p => (decimal?)p.SalePrice).FirstOrDefault(),
                        CoverImage = b.Images.Where(i => i.IsCover && i.IsActive).Select(i => i.ImageUrl).FirstOrDefault()
                    })
                    .FirstOrDefaultAsync();

                if (book != null)
                    books.Add(book);
            }

            return Ok(books);
        }

        [HttpGet("recommended")]
        public async Task<IActionResult> GetRecommendedBooks([FromQuery] int page = 1, [FromQuery] int pageSize = 6)
        {
            var query = _context.Books
                .AsNoTracking()
                .Where(b => b.IsActive)
                .OrderByDescending(b => b.Rating) // highest rated first
                .ThenByDescending(b => b.PublishedOn); // recently added

            var books = await query
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(b => new BookListDto
                {
                    Id = b.Id,
                    Title = b.Title,
                    Slug = b.Slug,
                    Author = b.Author.name,
                    Rating = b.Rating,
                    Price = b.Prices.Where(p => p.IsActive).Select(p => (decimal?)p.Price).FirstOrDefault(),
                    SalePrice = b.Prices.Where(p => p.IsActive).Select(p => (decimal?)p.SalePrice).FirstOrDefault(),
                    CoverImage = b.Images.Where(i => i.IsCover && i.IsActive).Select(i => i.ImageUrl).FirstOrDefault()
                })
                .ToListAsync();

            return Ok(books);
        }

        [HttpGet("free")]
        public async Task<IActionResult> GetFreeBooks([FromQuery] int page = 1, [FromQuery] int pageSize = 6)
        {
            var query = _context.Books
                .AsNoTracking()
                .Where(b => b.IsActive && b.Prices.Any(p => p.IsActive && p.SalePrice == 0))
                .OrderByDescending(b => b.PublishedOn);

            var books = await query
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(b => new BookListDto
                {
                    Id = b.Id,
                    Title = b.Title,
                    Slug = b.Slug,
                    Author = b.Author.name,
                    Rating = b.Rating,
                    Price = b.Prices.Where(p => p.IsActive).Select(p => (decimal?)p.Price).FirstOrDefault(),
                    SalePrice = b.Prices.Where(p => p.IsActive).Select(p => (decimal?)p.SalePrice).FirstOrDefault(),
                    CoverImage = b.Images.Where(i => i.IsCover && i.IsActive).Select(i => i.ImageUrl).FirstOrDefault()
                })
                .ToListAsync();

            return Ok(books);
        }
    }
}
