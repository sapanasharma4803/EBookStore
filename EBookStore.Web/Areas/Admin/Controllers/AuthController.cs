using DocumentFormat.OpenXml.Spreadsheet;
using EBookStore.Web.Data;
using EBookStore.Web.Models.ViewModels;
using EBookStore.Web.Service;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text;


namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    [AllowAnonymous]
    public class AuthController : Controller
    {
        private readonly MyDBContext _context;
        private readonly IUserService _userService;
        private readonly EmailService _emailService;

        public AuthController(MyDBContext context, IUserService userService, EmailService emailService)
        {
            _context = context;
            _userService = userService;
            _emailService = emailService;
        }

      

        [HttpGet]
        [AllowAnonymous]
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
        [AllowAnonymous]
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

            return View(new ChangePasswordViewModel());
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

            // Save old password to history
            _context.AdminPasswordHistories.Add(new AdminPasswordHistory
            {
                AdminUserId = adminUser.Id,
                PasswordHash = adminUser.Password,
                CreatedOn = DateTime.UtcNow
            });

            // Update password
            adminUser.Password = _userService.HashPassword(model.NewPassword);

            _context.Update(adminUser);
            await _context.SaveChangesAsync();

            // Keep only last 3 passwords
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

            // FORCE LOGOUT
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
        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> ForgotPassword(string email)
        {
            try
            {
                if (string.IsNullOrEmpty(email))
                {
                    ModelState.AddModelError("", "Email is required");
                    return View();
                }

                var user = await _context.adminUser.FirstOrDefaultAsync(u => u.Email == email && u.IsActive);
                if (user == null)
                {
                    ModelState.AddModelError("", "User not found");
                    return View();
                }

                var token = Guid.NewGuid().ToString();

               
                // TODO: Send email here
                string domain = "http://192.168.1.251:5050"; // system IP

                string resetLink = $"{domain}/Admin/Auth/ResetPassword?token={token}&email={email}";

                //var resetLink = Url.Action(
                //"ResetPassword",
                //"Auth",
                //new { area = "Admin", token = token, email = email },
                //Request.Scheme
                //);

                string body = $@"
            <h3>Password Reset Request</h3>
            <p>Click below link to reset your password:</p>
            <a href='{resetLink}'>Reset Password</a>
            <p>This link will expire soon.</p>
            ";

                await _emailService.SendEmailAsync(
                    email,
                    "Reset Your Password",
                    body
                );

                ViewBag.Message = "Password reset link sent to your email.";
                return View();
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", "Email sending failed: " + ex.Message);
                return View();
            }
        }
        [HttpGet]
        [AllowAnonymous]
        public IActionResult ResetPassword(string token, string email)
        {
            var model = new ResetPasswordViewModel
            {
                Token = token,
                Email = email
            };

            return View(model);
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var user = await _context.adminUser
                .FirstOrDefaultAsync(x => x.Email == model.Email);

            if (user == null)
            {
                ModelState.AddModelError("", "Invalid request");
                return View(model);
            }

            // 🔐 Validate token
            var resetToken = await _context.PasswordResetTokens
                .FirstOrDefaultAsync(x =>
                    x.Email == model.Email &&
                    x.Token == model.Token &&
                    !x.IsUsed &&
                    x.Expiry > DateTime.UtcNow);

            if (resetToken == null)
            {
                ModelState.AddModelError("", "Invalid or expired reset link.");
                return View(model);
            }

            // 🔐 Update password
            user.Password = _userService.HashPassword(model.NewPassword);

            // 🔐 Mark token used
            resetToken.IsUsed = true;

            _context.Update(user);
            _context.PasswordResetTokens.Update(resetToken);

            await _context.SaveChangesAsync();

            TempData["Success"] = "Password updated successfully";

            return RedirectToAction("Login");
        }

        //[HttpGet("shibboleth-user")]
        //public IActionResult GetShibbolethUser()
        //{
        //    var serverVars = HttpContext.Features.Get<IServerVariablesFeature>();

        //    var affiliation =
        //        serverVars?["eduPersonScopedAffiliation"]
        //        ?? Request.Headers["eduPersonScopedAffiliation"].FirstOrDefault()
        //        ?? "";

        //    var entitlement =
        //        serverVars?["eduPersonEntitlement"]
        //        ?? Request.Headers["eduPersonEntitlement"].FirstOrDefault()
        //        ?? "";

        //    var targetedId =
        //        serverVars?["eduPersonTargetedID"]
        //        ?? Request.Headers["eduPersonTargetedID"].FirstOrDefault()
        //        ?? "";

        //    //    var allowedAffiliations = new[]
        //    //    {
        //    //    "student@grkarelaw.edu.in",
        //    //    "staff@grkarelaw.edu.in",
        //    //    "faculty@grkarelaw.edu.in",
        //    //    "member@grkarelaw.edu.in",
        //    //    "researchscholar@grkarelaw.edu.in"
        //    //};

        //    //    if (string.IsNullOrWhiteSpace(affiliation))
        //    //    {
        //    //        return Unauthorized(new
        //    //        {
        //    //            isAuthenticated = false,
        //    //            message = "Shibboleth session not found"
        //    //        });
        //    //    }

        //    //    if (!allowedAffiliations.Contains(affiliation) ||
        //    //        entitlement != "https://www.grkarelaw.edu.in/")
        //    //    {
        //    //        return Unauthorized(new
        //    //        {
        //    //            isAuthenticated = false,
        //    //            message = "Invalid Shibboleth attributes",
        //    //            affiliation,
        //    //            entitlement
        //    //        });
        //    //    }

        //    return Ok(new
        //    {
        //        isAuthenticated = !string.IsNullOrEmpty(affiliation),
        //        affiliation,
        //        entitlement,
        //        targetedId
        //    });
        //}
    }
}
