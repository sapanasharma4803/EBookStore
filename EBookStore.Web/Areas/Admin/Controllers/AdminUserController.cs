using EBookStore.Web.Data;
using EBookStore.Web.Helper;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class AdminUserController : Controller
    {
        private readonly IAdminUserService _service;

        public AdminUserController(IAdminUserService service)
        {
            _service = service;
        }

        // Grid list with search and pagination
        public async Task<IActionResult> Index(string? search, int page = 1, int pageSize = 30)
        {
            var result = await _service.SearchAsync(search, page, pageSize);

            ViewBag.Search = search;
            ViewBag.Page = page;
            ViewBag.PageSize = pageSize;
            ViewBag.Total = result.Total;

            var pagination = PaginationHelper.GetPaginationRange(result.Total, page, pageSize);
            ViewBag.StartPage = pagination.startPage;
            ViewBag.EndPage = pagination.endPage;

            return View(result.Items);
        }

        // Modal: Create/Edit/View
        public async Task<IActionResult> CreateEdit(int id, string mode = "edit")
        {
            AdminUser model = id == 0
                                ? new AdminUser
                                {
                                    Email = "",
                                    Password = ""
                                }
                                : await _service.GetByIdAsync(id);
            ViewBag.Mode = mode;           
            ViewBag.Roles = await _service.GetAllActiveAsync();
            return PartialView("_CreateEdit", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(AdminUser model)
        {
            ModelState.Remove(nameof(AdminUser.PasswordHash));

            // Require Password only on CREATE
            if (model.Id == 0 && string.IsNullOrEmpty(model.Password))
            {
                ModelState.AddModelError("Password", "Password is required");
                return PartialView("_CreateEdit", model);
            }

            if (!ModelState.IsValid)
            {
                // Return validation errors as JSON
                var errors = ModelState
                    .Where(x => x.Value.Errors.Count > 0)
                    .ToDictionary(
                        kvp => kvp.Key,
                        kvp => kvp.Value.Errors.Select(e => e.ErrorMessage).ToArray()
                    );

                return BadRequest(new { errors });
            }

            // Duplicate name check
            bool existName = await _service.ExistsAsync(model.Email, model.Id);
            if (existName && !string.IsNullOrEmpty(model.Email))
            {
                ModelState.AddModelError("email", "Email already exists.");
                return PartialView("_CreateEdit", model);
            }

            // Handle Profile Image upload
            if (model.ProfileImageFile != null && model.ProfileImageFile.Length > 0)
            {
                var folder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot/upload/adminuser");
                Directory.CreateDirectory(folder);

                var fileName = Guid.NewGuid() + Path.GetExtension(model.ProfileImageFile.FileName);
                var filePath = Path.Combine(folder, fileName);

                using var stream = new FileStream(filePath, FileMode.Create);
                await model.ProfileImageFile.CopyToAsync(stream);

                model.ProfileImage = fileName;
            }

            if (model.Id == 0)
            {
                model.Password = BCrypt.Net.BCrypt.HashPassword(model.Password!);
                model.UserRoles = new List<UserRole> { new UserRole { RoleId = model.UserRoleId } };
                await _service.AddAsync(model);
            }
            else
            {
                var user = await _service.GetByIdAsync(model.Id);
                if (user == null) return NotFound();

                user.FullName = model.FullName;
                user.Email = model.Email;
                user.Mobile = model.Mobile;
                user.IsActive = model.IsActive;

                if (!string.IsNullOrEmpty(model.Password))
                    user.Password = BCrypt.Net.BCrypt.HashPassword(model.Password);

                if (!string.IsNullOrEmpty(model.ProfileImage))
                    user.ProfileImage = model.ProfileImage;

                user.UserRoles = new List<UserRole> { new UserRole { RoleId = model.UserRoleId } };

                await _service.UpdateAsync(user);
            }

            return Json(new { success = true });
        }

        [HttpPost]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            await _service.DeleteAsync(id);
            return Json(new { success = true });
        }

        [HttpPost]
        public async Task<IActionResult> ChangeStatus(int id)
        {
            var user = await _service.GetByIdAsync(id);
            if (user != null)
            {
                user.IsActive = !user.IsActive;
                await _service.UpdateAsync(user);
            }
            return Ok(user?.IsActive.ToString());
        }
    }
}
