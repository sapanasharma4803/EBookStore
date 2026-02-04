using DocumentFormat.OpenXml.Wordprocessing;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class BookPerformanceReportService : IBookPerformanceReportService
    {
        private readonly MyDBContext _context;
        public BookPerformanceReportService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<(List<BookPerformanceReportDto> Items, int Total)> SearchAsync(
            string? category,
            string? author,
            string? publisher,
            DateTime? fromDate,
            DateTime? toDate,
            int page,
            int pageSize)
        {
            var query = _context.Books.Include(b => b.BookCategories).AsQueryable();

            //if (!string.IsNullOrWhiteSpace(category))
            //    query = query.Where(x => x.BookCategories == category);
            if (!string.IsNullOrWhiteSpace(author))
                query = query.Where(x => x.Author.name == author);
            //if (!string.IsNullOrWhiteSpace(publisher))
            //    query = query.Where(x => x.Publisher == publisher);
            if (fromDate.HasValue)
                query = query.Where(x => x.PublishedOn >= fromDate.Value);
            if (toDate.HasValue)
                query = query.Where(x => x.PublishedOn <= toDate.Value);

            int total = await query.CountAsync();

            var items = await query
                .OrderBy(x => x.Title)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(x => new BookPerformanceReportDto
                {
                    BookId = x.Id,
                    BookTitle = x.Title,
                    ISBN = x.ISBN,
                    Author = x.Author.name,
                    //Category = x.Category,
                    //Price = x.Price,
                    //TotalUnitsSold = x.OrderItems.Sum(oi => oi.Quantity),
                    //TotalRevenue = x.OrderItems.Sum(oi => oi.TotalAmount),
                    //AverageRating = x.Rating,
                    //TotalReviews = x.Reviews.Count,
                    //LicensingType = x.LicensingType
                }).ToListAsync();

            return (items, total);
        }

        public async Task<List<BookPerformanceReportDto>> ExportAsync(
            string? category, string? author, string? publisher,
            DateTime? fromDate, DateTime? toDate)
        {
            return await BuildQuery(category, author, publisher, fromDate, toDate)
                .ToListAsync();
        }

        private IQueryable<BookPerformanceReportDto> BuildQuery(
            string? category, string? author, string? publisher,
            DateTime? fromDate, DateTime? toDate)
        {
            var query = _context.Books.Include(b => b.BookCategories).AsQueryable();

            //if (!string.IsNullOrWhiteSpace(category))
            //    query = query.Where(x => x.BookCategories == category);
            if (!string.IsNullOrWhiteSpace(author))
                query = query.Where(x => x.Author.name == author);
            //if (!string.IsNullOrWhiteSpace(publisher))
            //    query = query.Where(x => x.Publisher == publisher);
            if (fromDate.HasValue)
                query = query.Where(x => x.PublishedOn >= fromDate.Value);
            if (toDate.HasValue)
                query = query.Where(x => x.PublishedOn <= toDate.Value);

            return query
                .OrderBy(x => x.Title)
                .Select(x => new BookPerformanceReportDto
                {
                    BookId = x.Id,
                    BookTitle = x.Title,
                    ISBN = x.ISBN,
                    Author = x.Author.name,
                    //Category = x.Category,
                    //Price = x.Price,
                    //TotalUnitsSold = x.OrderItems.Sum(oi => oi.Quantity),
                    //TotalRevenue = x.OrderItems.Sum(oi => oi.TotalAmount),
                    //AverageRating = x.Rating,
                    //TotalReviews = x.Reviews.Count,
                    //LicensingType = x.LicensingType
                });
        }
    }
}
