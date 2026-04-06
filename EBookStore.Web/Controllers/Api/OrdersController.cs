using EBookStore.Web.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/orders")]
    [ApiController]
    [Authorize] // 🔐 ENFORCE LOGIN
    public class OrdersController : ControllerBase
    {
        private readonly MyDBContext _context;

        public OrdersController(MyDBContext context)
        {
            _context = context;
        }

        // ===========================
        // GET: api/orders/my
        // ===========================
        [HttpGet("my")]
        public async Task<IActionResult> GetMyOrders()
        {
            int userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

            var orders = await _context.Orders
                .Where(o => o.user_id == userId)
                .Include(o => o.items)
                .ToListAsync();

            if (!orders.Any())
                return Ok(new List<object>());

            var bookIds = orders
                .SelectMany(o => o.items)
                .Select(i => i.book_id)
                .Distinct()
                .ToList();

            var books = await _context.Books
                .Where(b => bookIds.Contains(b.Id))
                .Include(b => b.Images)
                .Include(b => b.BookCategories)
                    .ThenInclude(bc => bc.Category)
                .ToListAsync();

            var result = orders.Select(o => new
            {
                o.id,
                o.total_amount,
                o.status,
                items = o.items.Select(i =>
                {
                    var book = books.FirstOrDefault(b => b.Id == i.book_id);

                    return new
                    {
                        i.id,
                        i.book_id,
                        i.quantity,
                        i.price,
                        bookName = book?.Title,
                        author = book?.Author,
                        format = book?.BookCategories
                                    .Select(bc => bc.Category.Name)
                                    .FirstOrDefault() ?? "Print Books",
                        imageUrl = book?.Images.FirstOrDefault()?.ImageUrl
                                   ?? "/default-book.png"
                    };
                })
            });

            return Ok(result);
        }

        // ===========================
        // GET: api/orders/{orderId}
        // ===========================
        [HttpGet("{orderId}")]
        public async Task<IActionResult> GetOrder(int orderId)
        {
            int userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

            var order = await _context.Orders
                .Include(o => o.items)
                .FirstOrDefaultAsync(o =>
                    o.id == orderId && o.user_id == userId);

            if (order == null)
                return NotFound("Order not found");

            var bookIds = order.items.Select(i => i.book_id).Distinct();

            var books = await _context.Books
                .Where(b => bookIds.Contains(b.Id))
                .Include(b => b.Images)
                .Include(b => b.BookCategories)
                    .ThenInclude(bc => bc.Category)
                .ToListAsync();

            var result = new
            {
                order.id,
                order.total_amount,
                order.status,
                items = order.items.Select(i =>
                {
                    var book = books.FirstOrDefault(b => b.Id == i.book_id);

                    return new
                    {
                        i.id,
                        i.book_id,
                        i.quantity,
                        i.price,
                        bookName = book?.Title ?? "Unknown",
                        Author = book?.Author.name ?? "Unknown",
                        format = book?.BookCategories
                                    .Select(bc => bc.Category.Name)
                                    .FirstOrDefault() ?? "Print Books",
                        imageUrl = book?.Images.FirstOrDefault()?.ImageUrl
                                   ?? "/default-book.png"
                    };
                })
            };

            return Ok(result);
        }
    }
}
