using EBookStore.Web.Base;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/home")]
    [ApiController]
    public class HomeApiController : BaseApiController
    {
        [HttpGet]
        public IActionResult GetHomeData()
        {
           

            return Success(new
            {
                siteName = "EbookStore",
                bannerTitle = "Read Anytime, Anywhere",
                featuredBooks = new List<object>()
            }, "Success");

            //return Success(settings, "success");

            // return Failure("Invalid email or password");
        }
    }
}
