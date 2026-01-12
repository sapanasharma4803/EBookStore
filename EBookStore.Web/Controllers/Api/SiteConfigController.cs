using EBookStore.Web.Base;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/site")]
    [ApiController]
    public class SiteConfigController : BaseApiController
    {
        private readonly ISiteSettingService _service;

        public SiteConfigController(ISiteSettingService service)
        {
            _service = service;
        }
        [HttpGet("config")]
        public async Task<IActionResult> GetConfig()
        {

            var config = await _service.GetActiveAsync();
            if (config == null)
                return NotFound("Site configuration not found");

            return Success(config, "Success");

        }
    }

}
