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
                    // Check Other Admin User Here
                    //_context.SubAdminUsers
                    //var subuser = await _context.SubAdminUsers.FirstOrDefaultAsync(u => u.Email == model.Username && u.IsActive);

                    //if (subuser != null && _userService.VerifyPassword(model.Password, subuser.Password))
                    //{
                    //    HttpContext.Session.SetString("SubAdminLoggedIn", model.Username);
                    //    HttpContext.Session.SetString("AdminLoggedIn", model.Username);
                    //    HttpContext.Session.SetString("Role", "SubAdmin");
                    //    TempData["AdminLoggedIn"] = model.Username;

                    //    await SignInUser(model.Username, model.Password, model.RememberMe);

                    //    return RedirectToAction("Index", "Dashboard", new { area = "Admin" });
                    //}
                    //else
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
            if (ModelState.IsValid)
            {
                string? adminUsername = HttpContext.Session.GetString("AdminLoggedIn");
                if (string.IsNullOrEmpty(adminUsername))
                {
                    return View();
                }

                // Check if the new password matches the confirmation
                if (model.NewPassword != model.ConfirmPassword)
                {
                    ModelState.AddModelError("ConfirmPassword", "Passwords do not match.");
                    return View(model);
                }

                if (model.CurrentPassword == model.NewPassword)
                {
                    ModelState.AddModelError("NewPassword", "Password must be different from existing password.");
                    return View(model);
                }

                var adminUser = await _context.adminUser.FirstOrDefaultAsync(u => u.Email == adminUsername && u.IsActive);

                if (adminUser != null && _userService.VerifyPassword(model.CurrentPassword, adminUser.Password))
                {
                    adminUser.Password = _userService.HashPassword(model.NewPassword);
                    adminUser.LastLogin = DateTime.Now;

                    _context.Update(adminUser);
                    await _context.SaveChangesAsync();

                    TempData["Success"] = "Password updated successfully.";
                    return RedirectToAction("ChangePassword", "Auth", new { area = "Admin" });
                }
                else
                {
                    ModelState.AddModelError(string.Empty, "Invalid username or password.");
                }
            }
            return View();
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
