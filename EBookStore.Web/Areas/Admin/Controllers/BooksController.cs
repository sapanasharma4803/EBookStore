using EBookStore.Web.DTOs;
using EBookStore.Web.Helper;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class BooksController : Controller
    {
        private readonly IBookService _service;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public BooksController(IBookService service, IHttpContextAccessor httpContextAccessor)
        {
            _service = service;
            _httpContextAccessor = httpContextAccessor;
        }

        // =======================
        // INDEX / GRID
        // =======================
        public async Task<IActionResult> Index(string? search, int page = 1, int pageSize = 20)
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

        // =======================
        // CREATE / EDIT MODAL
        // =======================
        private async Task LoadDropdowns(BookDto model)
        {
            var authors = await _service.GetAuthorDropdownAsync();            
            ViewBag.Authors = new SelectList(
                authors,
                "Key",
                "Value",
                model.AuthorId
            );

            ViewBag.CategoryTree = await _service.GetCategoryTreeAsync();
        }

        public async Task<IActionResult> CreateEdit(int id, string mode = "edit")
        {
            BookDto model = id == 0
                ? new BookDto { IsActive = true }
                : await _service.GetByIdAsync(id) ?? new BookDto { IsActive = true };

            ViewBag.Mode = mode;
            await LoadDropdowns(model);

            return PartialView("_CreateEdit", model);
        }

        // =======================
        // SAVE (ADD / UPDATE)
        // =======================
        [HttpPost]
        public async Task<IActionResult> Save(BookDto model, IFormFile? BannerImage, string? TagsRaw)
        {
            if (model.Prices == null || !model.Prices.Any())
            {
                await LoadDropdowns(model);
                ModelState.AddModelError("Prices", "Please add at least one price");
                return PartialView("_CreateEdit", model);
            }
            else
            {
                for (int i = 0; i < model.Prices.Count; i++)
                {
                    var p = model.Prices[i];

                    if (!p.BookType.HasValue)
                        ModelState.AddModelError($"Prices[{i}].BookType", "Format is required");

                    if (!p.Currency.HasValue)
                        ModelState.AddModelError($"Prices[{i}].Currency", "Currency is required");

                    if (p.Price <= 0)
                        ModelState.AddModelError($"Prices[{i}].Price", "Price must be greater than zero");
                }
            }

            if (!ModelState.IsValid)
            {
                await LoadDropdowns(model);
                return PartialView("_CreateEdit", model);
            }

            if (await _service.ExistsAsync(model.Title, model.Id))
            {
                ModelState.AddModelError("Title", "Book title already exists.");
                await LoadDropdowns(model);
                return PartialView("_CreateEdit", model);
            }

            model.Tags = TagsRaw?.Split(',', StringSplitOptions.RemoveEmptyEntries)
                                .Select(t => t.Trim()).ToList() ?? new List<string>();

            if (model.Id == 0)
                await _service.AddAsync(model);
            else
                await _service.UpdateAsync(model);

            if (BannerImage != null)
                await SaveBannerImage(model.Id, BannerImage);

            return Json(new { success = true });
        }

        // =======================
        // DELETE
        // =======================
        [HttpPost]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            await _service.DeleteAsync(id);
            return Json(new { success = true });
        }

        // =======================
        // UPLOAD BOOK IMAGES
        // =======================
        [HttpGet]
        public async Task<IActionResult> BookImages(int id)
        {
            var book = await _service.GetByIdAsync(id);
            if (book == null) return NotFound();

            return PartialView("_BookImages", book);
        }

        [HttpPost]
        public async Task<IActionResult> UploadBookImage(int bookId, List<IFormFile> images)
        {
            await _service.UploadBookImagesAsync(bookId, images);
            return RedirectToAction("Index");
        }

        // =======================
        // PRIVATE HELPER FOR BANNER
        // =======================
        private async Task SaveBannerImage(int bookId, IFormFile banner)
        {
            string folder = Path.Combine("wwwroot/upload/book_banner", bookId.ToString());
            Directory.CreateDirectory(folder);

            string ext = Path.GetExtension(banner.FileName);
            string filePath = Path.Combine(folder, "banner" + ext);

            using var fs = new FileStream(filePath, FileMode.Create);
            await banner.CopyToAsync(fs);

            //Build full hosting URL
            var request = _httpContextAccessor.HttpContext!.Request;
            var baseUrl = $"{request.Scheme}://{request.Host}";
            var imageUrl = $"{baseUrl}/upload/book_banner/{bookId}/banner{ext}";

            await _service.UpdateBannerAsync(
                bookId,
                imageUrl);
        }

        // =======================
        // BOOK ASSIGN
        // =======================
        [HttpGet]
        public async Task<IActionResult> BookAssign(int id)
        {            
            var book = await _service.GetByIdAsync(id);
            if (book == null) return NotFound();

            ViewBag.States = await _service.GetActiveStatesAsync();            
            return PartialView("_BookAssigns", book);
        }

        [HttpGet]
        public async Task<IActionResult> GetDistrictsByState(int stateId)
        {
            try
            {
                var districts = await _service.GetActiveDistrictsAsync(stateId);
                return Json(districts.Select(d => new { d.Id, d.Name }));
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    error = true,
                    message = ex.Message,
                    inner = ex.InnerException?.Message
                });
            }
        }

        [HttpPost]
        public async Task<IActionResult> SaveBookStates(int bookId, List<BookStateDto> model)
        {
            if (model == null || !model.Any())
                return Json(new { success = false, message = "No assignments received" });

            foreach (var m in model)
                if (m.DistrictId == 0) m.DistrictId = null;

            if (model.Any(x =>
                x.Id == 0 && string.IsNullOrWhiteSpace(x.ImageUrl)))
            {
                return Json(new
                {
                    success = false,
                    message = "Image is required for newly added rows"
                });
            }

            var dup = model
                .GroupBy(x => new { x.StateId, x.DistrictId })
                .Any(g => g.Count() > 1);

            if (dup)
                return Json(new { success = false, message = "Duplicate State / District not allowed" });

            await _service.SaveBookStatesAsync(bookId, model);

            return Json(new { success = true });
        }

        [HttpPost]
        public async Task<IActionResult> UploadBookStateImage(
    int bookId,
    int stateId,
    int? districtId,
    IFormFile image)
        {
            if (image == null || image.Length == 0)
                return BadRequest("Image is required");

            var fileName = $"{Guid.NewGuid()}{Path.GetExtension(image.FileName)}";
            var uploadPath = Path.Combine(
                Directory.GetCurrentDirectory(),
                "wwwroot/upload/bookstate"
            );

            if (!Directory.Exists(uploadPath))
                Directory.CreateDirectory(uploadPath);

            var filePath = Path.Combine(uploadPath, fileName);

            using var stream = new FileStream(filePath, FileMode.Create);
            await image.CopyToAsync(stream);

            var request = _httpContextAccessor.HttpContext!.Request;
            var baseUrl = $"{request.Scheme}://{request.Host}";
            var imageUrl = $"{baseUrl}/upload/bookstate/{fileName}";

            await _service.UpdateBookStateImage(
                bookId,
                stateId,
                districtId,
                imageUrl
            );

            // 🔑 RETURN URL
            return Json(new { imageUrl });
        }

        [HttpPost]
        public async Task<IActionResult> RemoveBookState(int id)
        {
            await _service.RemoveBookStateAsync(id);
            return Json(new { success = true });
        }
    }
}
