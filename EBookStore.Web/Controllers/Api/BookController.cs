using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Controllers.Api
{
    [ApiController]
    [Route("api/books")]
    public class BookController : BaseApiController
    {
        private readonly MyDBContext _context;

        public BookController(MyDBContext context)
        {
            _context = context;
        }

        // =========================================================
        // GET: api/books
        // =========================================================
        [HttpGet]
        public async Task<IActionResult> GetBooks(
            [FromQuery] string? categorySlug,
            [FromQuery] string? formatSlug,
            [FromQuery] string? stateSlug,
            [FromQuery] string? search,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20)
        {
            // -----------------------------------------------------
            // STEP 1: FILTER ONLY BOOK IDS (NO JOINS)
            // -----------------------------------------------------
            IQueryable<int> bookIdsQuery = _context.Books
                .AsNoTracking()
                .Where(b => b.IsActive)
                .Select(b => b.Id);

            if (!string.IsNullOrWhiteSpace(categorySlug))
            {
                bookIdsQuery = bookIdsQuery.Where(id =>
                    _context.BookCategories.Any(bc =>
                        bc.BookId == id &&
                        bc.Category.Slug == categorySlug));
            }

            if (!string.IsNullOrWhiteSpace(formatSlug))
            {
                bookIdsQuery = bookIdsQuery.Where(id =>
                    _context.BookCategories.Any(bc =>
                        bc.BookId == id &&
                        bc.Category.Slug == formatSlug));
            }

            if (!string.IsNullOrWhiteSpace(stateSlug))
            {
                bookIdsQuery = bookIdsQuery.Where(id =>
                    _context.BookStates.Any(bs =>
                        bs.BookId == id &&
                        bs.IsActive &&
                        bs.State.Name.Replace(" ", "-").ToLower() == stateSlug));
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                bookIdsQuery = bookIdsQuery.Where(id =>
                    _context.Books.Any(b =>
                        b.Id == id &&
                        (b.Title.Contains(search) ||
                         b.Author.name!.Contains(search) ||
                         b.ISBN!.Contains(search))));
            }

            // -----------------------------------------------------
            // STEP 2: DISTINCT + PAGINATION (CORRECT PLACE)
            // -----------------------------------------------------
            var bookIds = await bookIdsQuery
                .Distinct()
                .OrderByDescending(id => id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            if (!bookIds.Any())
                return Ok(new List<BookListDto>());

            // -----------------------------------------------------
            // STEP 3: FETCH BOOK CARDS (ONE ROW PER BOOK)
            // -----------------------------------------------------
            var books = await _context.Books
                .AsNoTracking()
                .Where(b => bookIds.Contains(b.Id))
                .Select(b => new BookListDto
                {
                    Id = b.Id,
                    Title = b.Title,
                    Slug = b.Slug,
                    Author = b.Author.name,
                    Rating = b.Rating,

                    Price = _context.BookPrices
                        .Where(p => p.BookId == b.Id && p.IsActive)
                        .Select(p => (decimal?)p.Price)
                        .FirstOrDefault(),

                    SalePrice = _context.BookPrices
                        .Where(p => p.BookId == b.Id && p.IsActive)
                        .Select(p => (decimal?)p.SalePrice)
                        .FirstOrDefault(),

                    CoverImage = _context.BookImages
                        .Where(i => i.BookId == b.Id && i.IsCover && i.IsActive)
                        .OrderBy(i => i.DisplayOrder)
                        .Select(i => i.ImageUrl)
                        .FirstOrDefault()
                })
                .ToListAsync();

            return Ok(books);
        }

        // =========================================================
        // GET: api/books/states
        // =========================================================
        [HttpGet("states")]
        public async Task<IActionResult> GetStates()
        {
            var states = await _context.States
                .AsNoTracking()
                .Where(s => s.IsActive)
                .OrderBy(s => s.Name)
                .Select(s => new
                {
                    s.Id,
                    s.Name,
                    Slug = s.Name.Replace(" ", "-").ToLower(),
                    s.StateMap,
                    BookCount = _context.BookStates.Count(bs => bs.StateId == s.Id)
                })
                .ToListAsync();

            return Ok(states);
        }

        // =========================================================
        // GET: api/books/{slug}
        // =========================================================
        [HttpGet("{slug}")]
        public async Task<IActionResult> GetBookDetail(string slug)
        {
            var book = await _context.Books
                .AsNoTracking()
                .Where(b => b.Slug == slug && b.IsActive)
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
                        })
                        .ToList(),

                    Prices = b.Prices
                        .Where(p => p.IsActive)
                        .Select(p => new BookPriceDto
                        {
                            BookType = p.BookType!.Value,
                            Price = p.Price,
                            SalePrice = p.SalePrice,
                            Currency = p.Currency
                        })
                        .ToList(),

                    Categories = b.BookCategories
                        .Select(c => c.Category.Name)
                        .ToList(),

                    Tags = b.Tags
                        .Select(t => t.Name)
                        .ToList()
                })
                .FirstOrDefaultAsync();

            if (book == null)
                return NotFound();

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
