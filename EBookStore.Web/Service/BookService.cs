using DocumentFormat.OpenXml.Bibliography;
using DocumentFormat.OpenXml.Wordprocessing;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class BookService : IBookService
    {
        private readonly MyDBContext _context;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public BookService(MyDBContext context, IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _httpContextAccessor = httpContextAccessor;
        }

        public async Task<BookDto?> GetByIdAsync(int id)
        {
            return await _context.Books
                .Where(b => b.Id == id)
                .Select(b => new BookDto
                {
                    Id = b.Id,
                    Title = b.Title,
                    SKU = b.SKU,                 // ✅ IMPORTANT
                    ISBN = b.ISBN,               // ✅ IMPORTANT
                    AuthorId = b.AuthorId,
                    CategoryIds = b.BookCategories.Select(c => c.CategoryId).ToList(),
                    Description = b.Description,
                    Edition = b.Edition,
                    Language = b.Language,
                    Rating = b.Rating,
                    PublishedOn = b.PublishedOn,
                    PublishedYear = b.PublishedYear,
                    WeightInGrams = b.WeightInGrams,
                    IsActive = b.IsActive,

                    Prices = b.Prices.Select(p => new BookPriceDto
                    {                        
                        BookType = p.BookType,
                        Currency = p.Currency,
                        Price = p.Price,
                        SalePrice = p.SalePrice
                    }).ToList(),

                    Tags = b.Tags.Select(t => t.Name).ToList(),

                    Images = b.Images.Select(i => new BookImageDto
                    {
                        Id = i.Id,
                        ImageUrl = i.ImageUrl
                    }).ToList(),

                    BookStates = b.BookStates.Select(bs => new BookStateDto
                    {
                        Id = bs.Id,
                        StateId = bs.StateId,
                        DistrictId = bs.DistrictId,
                        ImageUrl = bs.ImageUrl
                    }).ToList()
                })
                .FirstOrDefaultAsync();
        }

        public async Task<bool> ExistsAsync(string title, int excludeId)
        {
            return await _context.Books
                .AnyAsync(x => x.Title.ToLower() == title.ToLower() && x.Id != excludeId);
        }

        public async Task AddAsync(BookDto dto)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var book = new Book
                {
                    SKU = dto.SKU,                    
                    Title = dto.Title,
                    Description = dto.Description,
                    AuthorId = dto.AuthorId??0,
                    ISBN = dto.ISBN,
                    Edition = dto.Edition,
                    Language = dto.Language,
                    PublishedOn = dto.PublishedOn,
                    PublishedYear = dto.PublishedYear,
                    PageCount = 0,
                    WeightInGrams = dto.WeightInGrams,
                    Slug = dto.Slug,
                    Rating = dto.Rating,
                    IsActive = true
                };

                _context.Books.Add(book);
                await _context.SaveChangesAsync();

                SaveCategories(book.Id, dto.CategoryIds);
                await SavePricesAsync(book.Id, dto.Prices);
                await SaveTagsAsync(book.Id, dto.Tags);

                await tx.CommitAsync();
                dto.Id = book.Id;
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }

        public async Task UpdateAsync(BookDto dto)
        {
            if (dto.Id <= 0)
                throw new Exception("Invalid Book Id for update.");

            using var tx = await _context.Database.BeginTransactionAsync();

            var book = await _context.Books
                .Include(b => b.BookCategories)
                .Include(b => b.Prices)
                .Include(b => b.Tags)
                .FirstOrDefaultAsync(b => b.Id == dto.Id);

            if (book == null)
                throw new Exception($"Book not found. Id={dto.Id}");

            // Update main fields
            book.SKU = dto.SKU;
            book.Title = dto.Title;
            book.Description = dto.Description;
            book.AuthorId = dto.AuthorId??0;
            book.ISBN = dto.ISBN;
            book.Edition = dto.Edition;
            book.Language = dto.Language;
            book.PublishedOn = dto.PublishedOn;
            book.PublishedYear = dto.PublishedYear;
            book.PageCount = 0;
            book.WeightInGrams = dto.WeightInGrams;
            book.Slug = dto.Slug;
            book.Rating = dto.Rating;
            book.IsActive = true;

            // Remove old relations
            _context.BookCategories.RemoveRange(book.BookCategories);
            _context.BookPrices.RemoveRange(book.Prices);
            _context.BookTags.RemoveRange(book.Tags);

            await _context.SaveChangesAsync(); // 🔑 flush deletes

            // Re-insert
            SaveCategories(book.Id, dto.CategoryIds);
            await SavePricesAsync(book.Id, dto.Prices);
            await SaveTagsAsync(book.Id, dto.Tags);

            await _context.SaveChangesAsync();
            await tx.CommitAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var book = await _context.Books.FindAsync(id);
            if (book != null)
            {
                _context.Books.Remove(book);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<(List<BookDto> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.Books
                .Include(b => b.Author)
                .Include(b => b.BookCategories)
                    .ThenInclude(bc => bc.Category)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                query = query.Where(b =>
                    b.Title.Contains(search) ||
                    (b.Author != null && b.Author.name.Contains(search)));
            }

            int total = await query.CountAsync();

            var items = await query
                .OrderBy(b => b.Title)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(b => new BookDto
                {
                    Id = b.Id,
                    Title = b.Title,
                    AuthorName = b.Author != null ? b.Author.name : "",
                    ISBN = b.ISBN,
                    IsActive = b.IsActive,
                    CategoryNames = string.Join(", ",
                        b.BookCategories.Select(x => x.Category.Name))
                })
                .ToListAsync();

            return (items, total);
        }

        public async Task<List<CategoryTreeDto>> GetCategoryTreeAsync()
        {
            // 1. Get all categories
            var categories = await _context.category
                .Where(c => c.IsActive)
                .OrderBy(c => c.ParentCategoryId)
                .ThenBy(c => c.Name)
                .Select(c => new CategoryTreeDto
                {
                    Id = c.Id,
                    Name = c.Name,
                    ParentId = c.ParentCategoryId
                })
                .ToListAsync();

            // 2. Build lookup
            var lookup = categories.ToDictionary(c => c.Id);

            // 3. Build tree
            List<CategoryTreeDto> roots = new();

            foreach (var category in categories)
            {
                if (category.ParentId == null)
                {
                    roots.Add(category);
                }
                else if (lookup.ContainsKey(category.ParentId.Value))
                {
                    lookup[category.ParentId.Value]
                        .Children.Add(category);
                }
            }

            return roots;
        }

        public async Task<List<KeyValuePair<int, string>>> GetCategoryDropdownAsync()
        {
            return await _context.category
                .Where(x => x.IsActive)
                .OrderBy(x => x.Name)
                .Select(x => new KeyValuePair<int, string>(x.Id, x.Name))
                .ToListAsync();
        }

        public async Task<List<KeyValuePair<int, string>>> GetAuthorDropdownAsync()
        {
            return await _context.authors
                .Where(x => x.IsActive==1)
                .OrderBy(x => x.name)
                .Select(x => new KeyValuePair<int, string>(x.id, x.name))
                .ToListAsync();
        }

        public async Task UploadBookImagesAsync(int bookId, List<IFormFile> images)
        {
            string folder = Path.Combine("wwwroot/upload/book", bookId.ToString());
            Directory.CreateDirectory(folder);

            foreach (var file in images)
            {
                string fileName = Guid.NewGuid() + Path.GetExtension(file.FileName);
                string path = Path.Combine(folder, fileName);

                using var fs = new FileStream(path, FileMode.Create);
                await file.CopyToAsync(fs);

                //Build full hosting URL
                var request = _httpContextAccessor.HttpContext!.Request;
                var baseUrl = $"{request.Scheme}://{request.Host}";               

                _context.BookImages.Add(new BookImage
                {
                    BookId = bookId,
                    ImageUrl = $"{baseUrl}/upload/book/{bookId}/{fileName}"
                });
            }

            await _context.SaveChangesAsync();
        }

        public async Task UpdateBannerAsync(int bookId, string bannerUrl)
        {
            var book = await _context.Books.FindAsync(bookId);
            if (book == null)
                throw new Exception("Book not found");

            book.BannerImageUrl = bannerUrl;
            await _context.SaveChangesAsync();
        }

        public async Task DeleteBookImageAsync(int imageId)
        {
            var img = await _context.BookImages.FindAsync(imageId);
            if (img == null) return;

            _context.BookImages.Remove(img);
            await _context.SaveChangesAsync();
        }

        private void SaveCategories(int bookId, List<int> categoryIds)
        {
            var entities = categoryIds.Select(id => new BookCategory
            {
                BookId = bookId,
                CategoryId = id
            });

            _context.BookCategories.AddRange(entities);
        }

        private async Task SavePricesAsync(int bookId, List<BookPriceDto> prices)
        {
            if (prices == null || !prices.Any()) return;

            var entities = prices.Select(p => new BookPrice
            {
                BookId = bookId,
                BookType = p.BookType,
                Currency = p.Currency!.Value,
                Price = p.Price,
                SalePrice = p.SalePrice ?? 0
            }).ToList();

            _context.BookPrices.AddRange(entities);
            await _context.SaveChangesAsync();
        }

        private async Task SaveTagsAsync(int bookId, List<string>? tags)
        {
            // Remove old tags for this book
            var existingTags = await _context.BookTags
                .Where(t => t.BookId == bookId)
                .ToListAsync();

            if (existingTags.Any())
                _context.BookTags.RemoveRange(existingTags);

            if (tags == null || !tags.Any())
            {
                await _context.SaveChangesAsync();
                return;
            }

            // Normalize + distinct
            var normalizedTags = tags
                .Select(t => t.Trim())
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Select(t => t.ToLowerInvariant())
                .Distinct()
                .ToList();

            var newTags = normalizedTags.Select(t => new BookTag
            {
                Name = t,
                BookId = bookId
            });

            _context.BookTags.AddRange(newTags);
            await _context.SaveChangesAsync();
        }

        public async Task SaveBookStatesAsync(int bookId, List<BookStateDto> model)
        {
            var existing = await _context.BookStates
                .Where(x => x.BookId == bookId)
                .ToListAsync();

            // 🔥 DELETE REMOVED
            var incomingIds = model.Where(x => x.Id > 0).Select(x => x.Id).ToList();
            var toDelete = existing.Where(x => !incomingIds.Contains(x.Id)).ToList();

            if (toDelete.Any())
                _context.BookStates.RemoveRange(toDelete);

            // 🔁 UPSERT
            foreach (var m in model)
            {
                if (m.Id > 0)
                {
                    var e = existing.First(x => x.Id == m.Id);
                    e.StateId = m.StateId;
                    e.DistrictId = m.DistrictId;

                    if (!string.IsNullOrWhiteSpace(m.ImageUrl))
                        e.ImageUrl = m.ImageUrl;
                }
                else
                {
                    _context.BookStates.Add(new BookState
                    {
                        BookId = bookId,
                        StateId = m.StateId,
                        DistrictId = m.DistrictId,
                        ImageUrl = m.ImageUrl,
                        IsActive = true
                    });
                }
            }

            await _context.SaveChangesAsync();
        }

        public async Task UploadBookStateImageAsync(
            int bookId,
            int stateId,
            int? districtId,
            IFormFile image)
        {
            var districtFolder = districtId.HasValue
                ? districtId.Value.ToString()
                : "state";

            string folder = Path.Combine(
                "wwwroot/upload/book_state",
                bookId.ToString(),
                stateId.ToString(),
                districtFolder
            );

            Directory.CreateDirectory(folder);

            string fileName = Guid.NewGuid() + Path.GetExtension(image.FileName);
            string filePath = Path.Combine(folder, fileName);

            using var fs = new FileStream(filePath, FileMode.Create);
            await image.CopyToAsync(fs);

            var req = _httpContextAccessor.HttpContext!.Request;
            var baseUrl = $"{req.Scheme}://{req.Host}";
            var imageUrl =
                $"{baseUrl}/upload/book_state/{bookId}/{stateId}/{districtFolder}/{fileName}";

            var record = await _context.BookStates.FirstOrDefaultAsync(x =>
                x.BookId == bookId &&
                x.StateId == stateId &&
                x.DistrictId == districtId);

            if (record == null)
            {
                record = new BookState
                {
                    BookId = bookId,
                    StateId = stateId,
                    DistrictId = districtId,
                    IsActive = true
                };
                _context.BookStates.Add(record);
            }

            record.ImageUrl = imageUrl;
            await _context.SaveChangesAsync();
        }

        public async Task RemoveBookStateAsync(int id)
        {
            var item = await _context.BookStates.FindAsync(id);
            if (item != null)
            {
                _context.BookStates.Remove(item);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<List<States>> GetActiveStatesAsync()
        {
            return await _context.States
                .Where(x => x.IsActive)
                .OrderBy(x => x.Name)
                .ToListAsync();
        }

        public async Task<List<District>> GetActiveDistrictsAsync(int stateId)
        {
            return await _context.Districts
                .AsNoTracking()
                .Where(d => d.StateId == stateId && d.IsActive)
                .OrderBy(d => d.Name)
                .ToListAsync();
        }

        public async Task UpdateBookStateImage(
            int bookId,
            int stateId,
            int? districtId,
            string imageUrl)
        {
            if (string.IsNullOrEmpty(imageUrl))
                throw new Exception("Image URL is required.");

            // Try to find existing mapping
            var entity = await _context.BookStates.FirstOrDefaultAsync(x =>
                x.BookId == bookId &&
                x.StateId == stateId &&
                x.DistrictId == districtId);

            if (entity == null)
            {
                // Create new record if not exists
                entity = new BookState
                {
                    BookId = bookId,
                    StateId = stateId,
                    DistrictId = districtId,
                    ImageUrl = imageUrl
                };
                _context.BookStates.Add(entity);
            }
            else
            {
                // Update image if record exists
                entity.ImageUrl = imageUrl;
            }

            await _context.SaveChangesAsync();
        }           
    }
}
