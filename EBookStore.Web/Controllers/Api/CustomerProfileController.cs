using DocumentFormat.OpenXml.Office2016.Excel;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

[Authorize]
[ApiController]
[Route("api/customers")]
public class CustomerProfileController : ControllerBase
{
    private readonly MyDBContext _context;
    private readonly IWebHostEnvironment _env;
    private readonly IUserService _userService;

    public CustomerProfileController(
        MyDBContext context,
        IWebHostEnvironment env,
        IUserService userService)
    {
        _context = context;
        _env = env;
        _userService = userService;
    }

    // 🔹 GET: api/customers
    protected int GetCustomerId()
    {
        var id =
            User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? User.FindFirst("UserId")?.Value;

        if (string.IsNullOrEmpty(id))
            throw new UnauthorizedAccessException("CustomerId not found in token");

        return int.Parse(id);
    }

    // 🔹 GET: api/customers    
    [HttpGet]
    public async Task<IActionResult> GetCustomerProfile()
    {
        //var userId = User.FindFirst("UserId")?.Value;
        //int customerId = !string.IsNullOrEmpty(userId)? int.Parse(userId):0;       
        int customerId =GetCustomerId();

        var user = await _context.Customers
            .Where(x => x.CustomerId == customerId)
            .Select(x => new
            {
                x.CustomerId,
                x.CustomerName,
                x.MobileNumber,
                x.CustomerEmail,
                ProfileImage = x.ProfileImage == null
                    ? null
                    : x.ProfileImage,
                Addresses = x.customerdeliveryaddresses                    
                    .OrderByDescending(a => a.IsPrimary)
                    .Select(a => new
                    {
                        a.Id,
                        a.Label,
                        a.AddressLine,
                        a.IsPrimary
                    })
            })
            .FirstOrDefaultAsync();

        if (user == null)
            return NotFound("Customer not found");

        return Ok(user);
    }

    // 🔹 POST: api/customers/customer-update-profile
    [HttpPost("customer-update-profile")]
    public async Task<IActionResult> UpdateCustomerProfile([FromBody] UpdateCustomerProfileDto model)
    {
        if (model == null)
            return BadRequest("Body is missing/invalid JSON.");

        model.Addresses ??= new List<CustomerDeliveryAddressDto>();

        var userId = User.FindFirst("UserId")?.Value;
        int customerId = !string.IsNullOrEmpty(userId) ? int.Parse(userId) : 1;

        var customer = await _context.Customers
            .Include(x => x.customerdeliveryaddresses)
            .FirstOrDefaultAsync(x => x.CustomerId == customerId);

        if (customer == null)
            return NotFound("Customer not found");

        customer.CustomerName = model.CustomerName?.Trim();
        customer.MobileNumber = model.MobileNumber?.Trim();

        // remove old
        if (customer.customerdeliveryaddresses?.Any() == true)
            _context.CustomerDeliveryAddresses.RemoveRange(customer.customerdeliveryaddresses);

        // rebuild list (cleaner than Clear + Add)
        customer.customerdeliveryaddresses = model.Addresses.Select(a => new CustomerDeliveryAddress
        {
            CustomerId = customer.CustomerId,
            Label = a.Label?.Trim(),
            AddressLine = a.AddressLine?.Trim(),
            IsPrimary = a.IsPrimary,
            CreatedAt = DateTime.UtcNow
        }).ToList();

        // ensure only one primary
        if (customer.customerdeliveryaddresses.Count > 0)
        {
            var firstPrimary = customer.customerdeliveryaddresses.FirstOrDefault(x => x.IsPrimary);
            foreach (var addr in customer.customerdeliveryaddresses)
                addr.IsPrimary = (addr == firstPrimary);

            if (firstPrimary == null)
            {
                var first = customer.customerdeliveryaddresses.FirstOrDefault();
                if (first != null) first.IsPrimary = true;
            }
        }

        await _context.SaveChangesAsync();
        return Ok(new { message = "Profile updated successfully" });
    }

    // 🔹 POST: api/customers/customer-upload-image
    [HttpPost("customer-upload-image")]
    public async Task<IActionResult> UploadCustomerProfileImage(IFormFile file)
    {
        if (file == null || file.Length == 0)
            return BadRequest("Invalid image file");

        var userId = User.FindFirst("UserId")?.Value;
        int customerId = !string.IsNullOrEmpty(userId) ? int.Parse(userId) : 1;

        var user = await _context.Customers.FindAsync(customerId);
        if (user == null)
            return NotFound("Customer not found");

        string uploadsFolder = Path.Combine(_env.WebRootPath, "upload/profile");
        Directory.CreateDirectory(uploadsFolder);

        string ext = Path.GetExtension(file.FileName);
        string fileName = $"customer_{customerId}_{Guid.NewGuid()}{ext}";
        string filePath = Path.Combine(uploadsFolder, fileName);

        using var stream = new FileStream(filePath, FileMode.Create);
        await file.CopyToAsync(stream);

        string relativePath = $"/upload/profile/{fileName}";
        string imageUrl = $"{Request.Scheme}://{Request.Host}{relativePath}";

        user.ProfileImage = imageUrl;
        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Profile image uploaded successfully",
            imageUrl
        });
    }

    // 🔹 POST: api/customers/customer-change-password   
    [HttpPost("customer-change-password")]
    public async Task<IActionResult> CustomerChangePassword(
        [FromBody] ChangePasswordDto model)
    {
        // 1️⃣ Basic validation
        if (model.NewPassword != model.ConfirmPassword)
            return BadRequest("Passwords do not match");

        if (model.NewPassword.Length < 8)
            return BadRequest("Password must be at least 8 characters long");

        // 2️⃣ Extract user safely
        //var userIdClaim = User.FindFirst("UserId")?.Value;
        var userIdClaim =
    User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
    ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value
    ?? User.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(userIdClaim))
            return Unauthorized();

        int customerId = int.Parse(userIdClaim);

        // 3️⃣ Load credential
        var credential = await _context.CustomerCredentials
            .FirstOrDefaultAsync(x => x.CustomerId == customerId);

        if (credential == null)
            return Unauthorized();

        // 4️⃣ Verify current password
        if (!_userService.VerifyPassword(
                model.CurrentPassword,
                credential.PasswordHash))
        {
            return BadRequest("Current password is incorrect");
        }

        // 5️⃣ Update password
        credential.PasswordHash =
            _userService.HashPassword(model.NewPassword);

        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Password changed successfully. Please login again."
        });
    }
}
