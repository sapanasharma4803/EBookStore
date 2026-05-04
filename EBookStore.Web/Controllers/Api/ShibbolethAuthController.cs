//using Microsoft.AspNetCore.Mvc;

//namespace EBookStore.Web.Controllers.Api
//{
//    [ApiController]
//    [Route("api/auth/shibboleth")]
//    public class ShibbolethAuthController : ControllerBase
//    {
//        [HttpGet("callback")]
//        public async Task<IActionResult> Callback(
//              [FromQuery] string? idp,
//              [FromQuery] string? mail,
//              [FromQuery] string? affiliation,
//              [FromQuery] string? entitlement)
//        {
//            if (string.IsNullOrWhiteSpace(mail))
//            {
//                //return RedirectFailed("missing_mail");
//            }

//            if (string.IsNullOrWhiteSpace(affiliation))
//            {
//                //return RedirectFailed("missing_affiliation");
//            }

//            if (string.IsNullOrWhiteSpace(entitlement))
//            {
//               // return RedirectFailed("missing_entitlement");
//            }

//            mail = mail.Trim().ToLowerInvariant();
//            affiliation = affiliation.Trim();
//            entitlement = entitlement.Trim();
//            idp = idp?.Trim();

//            var user;

//            //var user = await _db.ShibbolethUsers
//            //    .FirstOrDefaultAsync(x => x.Email == mail);

//            if (user == null)
//            {
//                user = new ShibbolethUser
//                {
//                    Email = mail,
//                    Idp = idp,
//                    Affiliation = affiliation,
//                    Entitlement = entitlement,
//                    IsActive = true,
//                    CreatedOn = DateTime.UtcNow,
//                    LastLoginOn = DateTime.UtcNow
//                };

//                _db.ShibbolethUsers.Add(user);
//            }
//            else
//            {
//                if (!user.IsActive)
//                {
//                    return RedirectFailed("user_inactive");
//                }

//                user.Idp = idp;
//                user.Affiliation = affiliation;
//                user.Entitlement = entitlement;
//                user.LastLoginOn = DateTime.UtcNow;
//            }

//            await _db.SaveChangesAsync();

//            var token = GenerateJwt(user);

//            Response.Cookies.Append("app_token", token, new CookieOptions
//            {
//                HttpOnly = true,
//                Secure = true,
//                SameSite = SameSiteMode.None,
//                Expires = DateTimeOffset.UtcNow.AddHours(GetJwtExpireHours())
//            });

//            var successUrl = _config["Shibboleth:ReactSuccessUrl"];

//            if (string.IsNullOrWhiteSpace(successUrl))
//            {
//                return Ok(new
//                {
//                    success = true,
//                    message = "Login successful, but ReactSuccessUrl is not configured."
//                });
//            }

//            return Redirect(successUrl);
//        }
//    }
//}
