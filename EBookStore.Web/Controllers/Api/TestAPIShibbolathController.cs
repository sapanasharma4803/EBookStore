using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Controllers.Api
{
    [ApiController]
    [Route("api/auth")]
    public class TestAPIShibbolathController : ControllerBase
    {
        [HttpGet("shibboleth-user")]
        public IActionResult GetShibbolethUser()
        {
            var serverVars = HttpContext.Features.Get<IServerVariablesFeature>();

            var affiliation =
                serverVars?["eduPersonScopedAffiliation"]
                ?? Request.Headers["eduPersonScopedAffiliation"].FirstOrDefault();

            var entitlement =
                serverVars?["eduPersonEntitlement"]
                ?? Request.Headers["eduPersonEntitlement"].FirstOrDefault();

            var targetedId =
                serverVars?["eduPersonTargetedID"]
                ?? Request.Headers["eduPersonTargetedID"].FirstOrDefault();

            return Ok(new
            {
                isAuthenticated = !string.IsNullOrEmpty(affiliation),
                affiliation,
                entitlement,
                targetedId
            });
            //return Ok(new
            //{
            //    isAuthenticated = true,
            //    affiliation = "staff@grkarelaw.edu.in",
            //    entitlement = "https://www.grkarelaw.edu.in/",
            //    targetedId = "TEST123"
            //});
        }

    }
}