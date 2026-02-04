using EBookStore.Web.Helper;
using EBookStore.Web.Models;
using EBookStore.Web.Models.Enum;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class MessageTemplateController : Controller
    {
        private readonly IMessageTemplateService _service;

        public MessageTemplateController(IMessageTemplateService service)
        {
            _service = service;
        }

        // List with search & pagination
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

        // Open modal for Create/Edit/View
        public async Task<IActionResult> CreateEdit(int id, string mode = "edit")
        {
            MessageTemplate model = id == 0 ? new MessageTemplate() : await _service.GetByIdAsync(id);
            ViewBag.Mode = mode; // view | edit
            ViewBag.TemplateTypes = new List<string> { "SMS", "Email" }; // Type dropdown
            return PartialView("_CreateEdit", model);
        }

        // Save AJAX
        [HttpPost]
        public async Task<IActionResult> Save(MessageTemplate model)
        {
            if (!ModelState.IsValid)
            {
                ViewBag.TemplateTypes = new List<string> { "SMS", "Email" };
                return PartialView("_CreateEdit", model);
            }

            // Optional: Duplicate check based on TemplateName
            bool exist = await _service.ExistsAsync(model.TemplateName, model.MessageTemplateId);
            if (exist)
            {
                ModelState.AddModelError("TemplateName", "Template name already exists.");
                ViewBag.TemplateTypes = new List<string> { "SMS", "Email" };
                return PartialView("_CreateEdit", model);
            }

            if (model.MessageTemplateId == 0)
                await _service.AddAsync(model);
            else
                await _service.UpdateAsync(model);

            return Json(new { success = true });
        }

        // Delete AJAX
        [HttpPost]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            await _service.DeleteAsync(id);
            return Json(new { success = true });
        }

        [HttpPost]
        public async Task<IActionResult> ChangeStatus(int id)
        {
            var template = await _service.GetByIdAsync(id);
            if (template != null)
            {
                template.Status = !template.Status;
                await _service.UpdateAsync(template);
            }
            return Ok(template?.Status.ToString());
        }
    }
}
