using EBookStore.Web.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/orders")]
    [ApiController]
    public class OrdersController : ControllerBase
    {
        readonly MyDBContext _context;
        private readonly IConfiguration _configuration;

        public OrdersController(MyDBContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        [HttpGet("user/{userId}")]
        public async Task<IActionResult> GetOrdersByUser(int userId)
        {
            var orders = await _context.Orders
                .Where(o => o.user_id == userId)
                .Include(o => o.items)
                .ToListAsync();

            if (!orders.Any())
                return NotFound("No orders found for this user");

            // Fetch all required book ids in one go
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
                o.user_id,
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
                        BookName = book?.Title,
                        Author = book?.Author,
                        Format = book?.BookCategories
                                    .Select(bc => bc.Category.Name)
                                    .FirstOrDefault() ?? "Print Books",
                        ImageUrl = book?.Images.FirstOrDefault()?.ImageUrl ?? "/default-book.png"
                    };
                })
            });

            return Ok(result);
        }

        [HttpGet("{orderId}")]
        public async Task<IActionResult> GetOrder(int orderId)
        {
            var order = await _context.Orders
                .Include(o => o.items)
                .FirstOrDefaultAsync(o => o.id == orderId);

            if (order == null)
                return NotFound("Order not found");

            var result = new
            {
                order.id,
                order.user_id,
                order.total_amount,
                order.status,
                items = order.items.Select(i =>
                {
                    var book = _context.Books.FirstOrDefault(b => b.Id == i.book_id);
                    return new
                    {
                        i.id,
                        i.book_id,
                        i.quantity,
                        i.price,
                        BookName = book?.Title ?? "Unknown",
                        Author = book?.Author.name ?? "Unknown",
                        Format = book?.BookCategories
                                    .Select(bc => bc.Category.Name)
                                    .FirstOrDefault() ?? "Print Books",
                        ImageUrl = book?.Images.FirstOrDefault()?.ImageUrl ?? "/default-book.png"
                    };
                })
            };

            return Ok(result);
        }
    }
}
