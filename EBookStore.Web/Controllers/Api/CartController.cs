using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

[Authorize]
[ApiController]
[Route("api/cart")]
public class CartController : BaseApiController
{
    private readonly MyDBContext _context;

    protected int UserId =>
        int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    public CartController(MyDBContext context)
    {
        _context = context;
    }

    // GET: api/cart
    [HttpGet]
    public async Task<IActionResult> GetCart()
    {
        var cart = await _context.cartitem
            .Where(c => c.UserId == UserId)
            .Select(c => new CartResponseDto
            {
                id = c.CartItemId,
                book_id = c.BookId,
                title = c.Book.Title,

                coverImage = c.Book.Images
                    .Where(i => i.IsCover && i.IsActive)
                    .Select(i => i.ImageUrl)
                    .FirstOrDefault() ?? "",

                price = c.Book.Prices
                    .Where(p => p.IsActive)
                    .Select(p => p.SalePrice)
                    .FirstOrDefault(),

                quantity = c.Quantity
            })
            .ToListAsync();

        return Ok(cart);
    }

    // POST: api/cart/add
    [HttpPost("add")]
    public async Task<IActionResult> AddToCart(AddToCartDto dto)
    {
        var item = new CartItem();        
        item = await _context.cartitem.FirstOrDefaultAsync(x =>
                     x.UserId == UserId &&
                     x.BookId == dto.book_id);

        if (item != null)
        {
            item.Quantity += dto.quantity;
        }
        else
        {
            await _context.cartitem.AddAsync(new CartItem
            {
                UserId = UserId,
                BookId = dto.book_id,
                Quantity = dto.quantity
            });
        }

        await _context.SaveChangesAsync();
        return Ok(new { message = "Item added to cart" });
    }

    // PUT: api/cart/{id}
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateQty(int id, AddToCartDto dto)
    {
        var item = await _context.cartitem
            .FirstOrDefaultAsync(x => x.CartItemId == id && x.UserId == UserId);

        if (item == null)
            return NotFound();

        item.Quantity = dto.quantity;
        await _context.SaveChangesAsync();

        return Ok();
    }

    // DELETE: api/cart/{id}
    [HttpDelete("{id}")]
    public async Task<IActionResult> Remove(int id)
    {
        var item = await _context.cartitem
            .FirstOrDefaultAsync(x => x.CartItemId == id && x.UserId == UserId);

        if (item == null)
            return NotFound();

        _context.cartitem.Remove(item);
        await _context.SaveChangesAsync();

        return Ok();
    }

    // POST: api/cart/merge
    [HttpPost("merge")]
    public async Task<IActionResult> MergeGuestCart(List<MergeCartDto> items)
    {
        foreach (var item in items)
        {
            var existing = await _context.cartitem.FirstOrDefaultAsync(x =>
                x.UserId == UserId && x.BookId == item.book_id);

            if (existing != null)
            {
                existing.Quantity += item.quantity;
            }
            else
            {
                await _context.cartitem.AddAsync(new CartItem   
                {
                    UserId = UserId,
                    BookId = item.book_id,
                    Quantity = item.quantity
                });
            }
        }

        await _context.SaveChangesAsync();
        return Ok(new { message = "Guest cart merged" });
    }
}
