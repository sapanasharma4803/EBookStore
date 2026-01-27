using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

[Authorize]
[ApiController]
[Route("api/wishlist")]
public class WishListController : ControllerBase
{
    private readonly MyDBContext _context;

    protected int UserId =>
        int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)
                  ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    public WishListController(MyDBContext context)
    {
        _context = context;
    }

    // ADD
    [HttpPost]
    public async Task<IActionResult> Add(AddWishlistDto dto)
    {
        var exists = await _context.wishlist
            .AnyAsync(x => x.user_id == UserId && x.book_id == dto.BookId);

        if (exists)
            return BadRequest("Already in wishlist");

        _context.wishlist.Add(new Wishlist
        {
            user_id = UserId,
            book_id = dto.BookId
        });

        await _context.SaveChangesAsync();
        return Ok();
    }

    // GET USER WISHLIST
    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var data = await _context.wishlist
            .Include(w => w.Book)
                .ThenInclude(b => b.Images)
            .Include(w => w.Book.Prices)
            .Where(w => w.user_id == UserId)
            .Select(w => new WishlistResponseDto
            {
                Id = w.id,
                BookId = w.book_id,
                Title = w.Book.Title,
                CoverImage = w.Book.Images
                    .Where(i => i.IsCover)
                    .Select(i => i.ImageUrl)
                    .FirstOrDefault()!,
                Price = w.Book.Prices
                    .Where(p => p.IsActive)
                    .Select(p => p.SalePrice)
                    .FirstOrDefault()
            })
            .ToListAsync();

        return Ok(data);
    }

    // REMOVE
    [HttpDelete("{id}")]
    public async Task<IActionResult> Remove(int id)
    {
        var item = await _context.wishlist
            .FirstOrDefaultAsync(x => x.id == id && x.user_id == UserId);

        if (item == null)
            return NotFound();

        _context.wishlist.Remove(item);
        await _context.SaveChangesAsync();
        return Ok();
    }

    // EXISTS (for heart icon)
    [HttpGet("exists/{bookId}")]
    public async Task<IActionResult> Exists(int bookId)
    {
        var exists = await _context.wishlist
            .AnyAsync(x => x.user_id == UserId && x.book_id == bookId);

        return Ok(exists);
    }
}