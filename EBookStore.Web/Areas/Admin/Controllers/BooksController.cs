using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class BooksController : Controller
    {
        private readonly ICategoryService _service;

        public BooksController(ICategoryService service)
        {
            _service = service;
        }
        public IActionResult Index(string? search, bool? isActive, int page = 1, int pageSize = 10)
        {
            ViewBag.Search = search;
            ViewBag.IsActive = isActive;
            ViewBag.Page = page;
            ViewBag.PageSize = pageSize;
            ViewBag.Total = 0;
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            ViewBag.Categories = await _service.SearchAsync("", null, 1, 9999);
            ViewBag.Tags = "";
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Edit()
        {
            ViewBag.Categories = await _service.SearchAsync("", null, 1, 9999);
            ViewBag.Tags = "";
            ViewBag.ImageUrl = "";
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Create(Book model)
        {
            ViewBag.Categories  = await _service.SearchAsync("", null, 1, 9999);
            ViewBag.Tags = "";
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Edit(Book model)
        {
            ViewBag.Categories = await _service.SearchAsync("", null, 1, 9999);
            ViewBag.Tags = "";
            ViewBag.ImageUrl = "";
            return View();
        }
    }
}
