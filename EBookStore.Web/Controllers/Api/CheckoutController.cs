using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace EBookStore.Web.Controllers.Api
{    
    [Authorize]
    [ApiController]
    [Route("api/checkouts")]
    public class CheckoutController : ControllerBase
    {
        readonly MyDBContext _context;
        private readonly IConfiguration _configuration;

        public CheckoutController(MyDBContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        /// <summary>
        /// Create Order + Order Items (Checkout)
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> Checkout([FromBody] CheckoutOrderRequestDto request)
        {
            if (request?.items == null || !request.items.Any())
                return BadRequest("Order items are required");

            // ✅ USER ID FROM JWT ONLY
            var userId = int.Parse(
                User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub)!
            );

            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                // ✅ Validate user
                var userExists = await _context.Customers
                    .AnyAsync(c => c.CustomerId == userId);

                if (!userExists)
                    return BadRequest("Invalid user");

                decimal calculatedTotal = 0;

                foreach (var item in request.items)
                {
                    if (item.quantity <= 0 || item.price <= 0)
                        return BadRequest("Invalid item quantity or price");

                    calculatedTotal += item.quantity * item.price;
                }

                // ✅ CREATE ORDER (JWT USER)
                var order = new Orders
                {
                    user_id = userId, // 🔥 FIXED
                    total_amount = calculatedTotal,
                    status = Models.Enum.OrderStatus.Pending,
                    CreatedAt = DateTime.UtcNow,
                    items = request.items.Select(i => new Order_Items
                    {
                        book_id = i.book_id,
                        quantity = i.quantity,
                        price = i.price
                    }).ToList()
                };

                _context.Orders.Add(order);
                await _context.SaveChangesAsync();

                // ✅ CLEAR CART (INSIDE TRANSACTION)
                var cartItems = await _context.cartitem
                    .Where(c => c.UserId == userId)
                    .ToListAsync();

                _context.cartitem.RemoveRange(cartItems);
                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Checkout successful",
                    order_id = order.id,
                    total_amount = calculatedTotal
                });
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return StatusCode(500, "Checkout failed");
            }
        }

        /// <summary>
        /// Get Order with Items
        /// </summary>
        [HttpGet("{orderId}")]
        public async Task<IActionResult> GetOrder(int orderId)
        {
            var order = await _context.Orders
                .Include(o => o.items)
                .FirstOrDefaultAsync(o => o.id == orderId);

            if (order == null)
                return NotFound("Order not found");

            return Ok(order);
        }
    }
}
