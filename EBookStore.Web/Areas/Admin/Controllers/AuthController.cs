using EBookStore.Web.Data;
using EBookStore.Web.Models.ViewModels;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class AuthController : Controller
    {
        private readonly MyDBContext _context;
        private readonly IUserService _userService;

        public AuthController(MyDBContext context, IUserService userService)
        {
            _context = context;
            _userService = userService;
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public IActionResult Login()
        {
            var isLoggedIn = HttpContext.Session.GetString("AdminLoggedIn") != null;
            if (isLoggedIn)
            {
                return RedirectToAction("Index", "Dashboard", new { area = "Admin" });
            }
            ModelState.Clear(); // Clear any automatic validation
            var model = new LoginViewModel();

            var savedUsername = Request.Cookies["RememberUsername"];
            var savedPassword = Request.Cookies["RememberPassword"];

            if (!string.IsNullOrEmpty(savedUsername) && !string.IsNullOrEmpty(savedPassword))
            {
                model.Username = savedUsername;
                model.Password = Encoding.UTF8.GetString(Convert.FromBase64String(savedPassword));
                model.RememberMe = true;
            }

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (ModelState.IsValid)
            {
                var user = await _context.adminUser.FirstOrDefaultAsync(u => u.Email == model.Username && u.IsActive);

                if (user != null && _userService.VerifyPassword(model.Password, user.Password))
                {
                    HttpContext.Session.SetString("AdminLoggedIn", model.Username);
                    HttpContext.Session.SetString("Role", "Admin");

                    TempData["AdminLoggedIn"] = model.Username;

                    await SignInUser(model.Username, model.Password, model.RememberMe);

                    return RedirectToAction("Index", "Dashboard", new { area = "Admin" });
                }
                else
                {
                    ModelState.AddModelError(string.Empty, "Invalid username or password.");
                }
            }
            model.Username = string.Empty;
            model.Password = string.Empty;
            return View(model);
        }

        private async Task SignInUser(string username, string password, bool rememberMe)
        {
            // Set persistent cookie if Remember Me checked
            if (rememberMe)
            {
                var cookieOptions = new CookieOptions
                {
                    Expires = DateTime.Now.AddDays(7), // Keep logged in for 7 days
                    HttpOnly = true,
                    Secure = true, // true for HTTPS
                    SameSite = SameSiteMode.Strict
                };
                Response.Cookies.Append("RememberUsername", username, cookieOptions);

                //Response.Cookies.Append("RememberPassword", password, cookieOptions);

                var encryptedPassword = Convert.ToBase64String(Encoding.UTF8.GetBytes(password));
                Response.Cookies.Append("RememberPassword", encryptedPassword, cookieOptions);
            }
            else
            {
                Response.Cookies.Delete("RememberUsername");
                Response.Cookies.Delete("RememberPassword");
            }
            await Task.CompletedTask;
        }

        [HttpGet]
        public IActionResult ChangePassword()
        {

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var adminUsername = HttpContext.Session.GetString("AdminLoggedIn");
            if (string.IsNullOrEmpty(adminUsername))
            {
                TempData["Error"] = "Session expired. Please login again.";
                return RedirectToAction("Login", "Auth", new { area = "Admin" });
            }

            if (model.CurrentPassword == model.NewPassword)
            {
                ModelState.AddModelError("NewPassword", "New password must be different from current password.");
                return View(model);
            }

            var adminUser = await _context.adminUser
                .FirstOrDefaultAsync(x => x.Email == adminUsername && x.IsActive);

            if (adminUser == null ||
                !_userService.VerifyPassword(model.CurrentPassword, adminUser.Password))
            {
                ModelState.AddModelError("CurrentPassword", "Current password is incorrect.");
                return View(model);
            }

            // 🔁 Check password reuse (last 3)
            var passwordHistory = await _context.AdminPasswordHistories
                .Where(x => x.AdminUserId == adminUser.Id)
                .OrderByDescending(x => x.CreatedOn)
                .Take(3)
                .ToListAsync();

            foreach (var old in passwordHistory)
            {
                if (_userService.VerifyPassword(model.NewPassword, old.PasswordHash))
                {
                    ModelState.AddModelError("NewPassword",
                        "You cannot reuse your last 3 passwords.");
                    return View(model);
                }
            }

            // 🔐 Save old password to history
            _context.AdminPasswordHistories.Add(new AdminPasswordHistory
            {
                AdminUserId = adminUser.Id,
                PasswordHash = adminUser.Password,
                CreatedOn = DateTime.UtcNow
            });

            // 🔐 Update password
            adminUser.Password = _userService.HashPassword(model.NewPassword);

            _context.Update(adminUser);
            await _context.SaveChangesAsync();

            // 🔐 Keep only last 3 passwords
            var oldPasswords = await _context.AdminPasswordHistories
                .Where(x => x.AdminUserId == adminUser.Id)
                .OrderByDescending(x => x.CreatedOn)
                .Skip(3)
                .ToListAsync();

            if (oldPasswords.Any())
            {
                _context.AdminPasswordHistories.RemoveRange(oldPasswords);
                await _context.SaveChangesAsync();
            }

            // 🔐 FORCE LOGOUT
            HttpContext.Session.Clear();
            Response.Cookies.Delete("RememberUsername");

            TempData["Success"] = "Password changed successfully. Please login again.";
            return RedirectToAction("Login", "Auth", new { area = "Admin" });
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public IActionResult LogOut()
        {
            HttpContext.Session.Clear();

            Response.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
            Response.Headers["Pragma"] = "no-cache";
            Response.Headers["Expires"] = "0";

            return RedirectToAction("Login", "Auth", new { area = "Admin" });
        }
    }
}
