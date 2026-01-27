using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/userprofiles")]   
    [ApiController]
    public class AdminProfileController : BaseApiController
    {
        readonly MyDBContext _context;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _env;
        private readonly IUserService _userService;

        public AdminProfileController(
            MyDBContext context, 
            IConfiguration configuration,
            IWebHostEnvironment env,
            IUserService userService)
        {
            _context = context;
            _configuration = configuration;
            _env = env;
            _userService = userService;
        }

        // 🔹 GET: api/userprofiles
        [HttpGet]
        public async Task<IActionResult> GetProfile()
        {
            //int adminId1 = int.Parse(
            //                    User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            //                    ?? User.FindFirst("UserId")!.Value
            //                );
            int adminId = 1;

            var user = await _context.adminUser
                        .Where(x => x.Id == adminId)
                        .Select(x => new
                        {
                            x.Id,
                            x.FullName,
                            x.Mobile,
                            x.Email,
                            x.ProfileImage,
                            Addresses = x.adminuseraddresses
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
                return NotFound("Admin user not found");

            return Ok(user);
        }

        // 🔹 POST: api/userprofiles/update-profile
        [HttpPost("update-profile")]
        public async Task<IActionResult> UpdateProfile(
            [FromBody] UpdateAdminProfileDto model)
        {
            int adminId = 1; // from JWT later

            var user = await _context.adminUser
                       .Include(x=>x.adminuseraddresses)
                       .FirstOrDefaultAsync(x => x.Id == adminId);

            if (user == null)
                return NotFound("Admin user not found");

            user.FullName = model.FullName;
            user.Mobile = model.Mobile;
            user.CreatedAt = DateTime.Now;

            // Remove old addresses
            _context.adminUserAddress.RemoveRange(user.adminuseraddresses);

            bool primaryAssigned = false;

            foreach (var addr in model.Addresses)
            {
                if (addr.IsPrimary && primaryAssigned)
                    addr.IsPrimary = false;

                if (addr.IsPrimary)
                    primaryAssigned = true;

                user.adminuseraddresses.Add(new AdminUserAddress
                {
                    Label = addr.Label,
                    AddressLine = addr.AddressLine,
                    IsPrimary = addr.IsPrimary,
                    CreatedAt=DateTime.Now
                });
            }

            // Ensure at least one primary
            if (user.adminuseraddresses.Any() &&
                !user.adminuseraddresses.Any(a => a.IsPrimary))
            {
                user.adminuseraddresses.First().IsPrimary = true;
            }

            await _context.SaveChangesAsync();

            return Ok(new { message = "Profile updated successfully" });
        }

        // 🔹 POST: api/userprofiles/upload-image
        [HttpPost("upload-image")]
        public async Task<IActionResult> UploadProfileImage(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return BadRequest("Invalid image file");

            //int adminId = int.Parse(User.FindFirst("UserId")!.Value);
            int adminId = 1; // replace with claim later

            var user = await _context.adminUser.FindAsync(adminId);
            if (user == null)
                return NotFound("Admin user not found");

            string uploadsFolder = Path.Combine(_env.WebRootPath, "upload/profile");
            if (!Directory.Exists(uploadsFolder))
                Directory.CreateDirectory(uploadsFolder);

            string fileExt = Path.GetExtension(file.FileName);
            string fileName = $"admin_{adminId}_{Guid.NewGuid()}{fileExt}";
            string filePath = Path.Combine(uploadsFolder, fileName);

            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }
            // Build full hosting URL
            var imageUrl = $"{Request.Scheme}://{Request.Host}{user.ProfileImage}";

            // Save relative path in DB
            user.ProfileImage = imageUrl;
            await _context.SaveChangesAsync();            

            return Ok(new
            {
                message = "Profile image uploaded successfully",
                imageUrl
            });
        }

        // 🔹 POST: api/userprofiles/change-password
        [HttpPost("change-password")]
        public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordDto model)
        {
            if (model.NewPassword != model.ConfirmPassword)
                return BadRequest("New password and confirm password do not match");

            //int adminId = int.Parse(User.FindFirst("UserId")!.Value);
            int adminId = 1;
            var adminUser = await _context.adminUser.FirstOrDefaultAsync(u => u.Id == adminId);

            if (adminUser != null && _userService.VerifyPassword(model.CurrentPassword, adminUser.Password))
            {                
                await _context.SaveChangesAsync();
            }
            else
            {
                return BadRequest("Current password is incorrect");
            }

            return Ok(new { message = "Password changed successfully" });
        }
    }
}
