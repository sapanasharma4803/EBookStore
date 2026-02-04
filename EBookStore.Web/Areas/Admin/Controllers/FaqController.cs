using EBookStore.Web.DTOs;
using EBookStore.Web.Helper;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class FaqController : Controller
    {
        private readonly IFaqService _service;

        public FaqController(IFaqService service)
        {
            _service = service;
        }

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

        public async Task<IActionResult> CreateEdit(int id, string mode = "edit")
        {
            FaqDto model = id == 0
                ? new FaqDto()
                : await _service.GetByIdAsync(id);

            ViewBag.Mode = mode; // view | edit
            return PartialView("_CreateEdit", model);
        }

        [HttpPost]
        public async Task<IActionResult> Save(FaqDto model)
        {
            if (!ModelState.IsValid)
                return PartialView("_CreateEdit", model);

            bool exists = await _service.ExistsAsync(model.Question, model.Id);

            if (exists)
            {
                ModelState.AddModelError("Question", "Question already exists.");
                return PartialView("_CreateEdit", model);
            }

            if (model.Id == 0)
                await _service.AddAsync(model);
            else
                await _service.UpdateAsync(model);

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
            var faqLink = await _service.GetByIdAsync(id);
            if (faqLink != null)
            {
                faqLink.IsActive = (short)(faqLink.IsActive==1?0:1);
                await _service.UpdateAsync(faqLink);
            }
            return Ok(faqLink?.IsActive.ToString());
        }
    }
}
