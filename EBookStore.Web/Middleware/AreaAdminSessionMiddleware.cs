using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace EBookStore.Web.Middleware
{
    public class AreaAdminSessionMiddleware
    {
        private readonly RequestDelegate _next;

        public AreaAdminSessionMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var path = context.Request.Path.Value?.ToLower();
            var area = context.Request.RouteValues["area"]?.ToString()?.ToLower();

            var urlHelperFactory = context.RequestServices.GetRequiredService<IUrlHelperFactory>();

            var actionContext = new ActionContext(
                context,
                context.GetRouteData(), // Retrieves current route values
                new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor()
            );

            var urlHelper = urlHelperFactory.GetUrlHelper(actionContext);

          

            if (path != null && (IsStaticFileRequest(path)))
            {
                await _next(context);
                return;
            }
            if (area == "admin")
            {
                var pathLower = path?.ToLower() ?? "";

                // ✅ Allow public auth pages
                var allowedPaths = new[]
                {
        "/admin/auth/login",
        "/admin/auth/forgotpassword",
        "/admin/auth/changepassword",
        "/admin/auth/resetpassword"
    };

                if (!allowedPaths.Any(p => pathLower.StartsWith(p)))
                {
                    var isLoggedIn = context.Session.GetString("AdminLoggedIn") != null;

                    if (!isLoggedIn)
                    {
                        var redirectUrl = urlHelper.Action("Login", "Auth", new { area = "Admin" });
                        context.Response.Redirect(redirectUrl ?? "/Admin/Auth/Login");
                        return;
                    }
                }
            }
            //if (area == "admin" && !path!.Contains("/auth/login"))
            //{


            //    var isLoggedIn = context.Session.GetString("AdminLoggedIn") != null;
            //    if (!isLoggedIn)
            //    {
            //        var redirectUrl = urlHelper.Action("Login", "Auth", new { area = "Admin" });

            //        if (!string.IsNullOrEmpty(redirectUrl))
            //        {
            //            context.Response.Redirect(redirectUrl);
            //        }
            //        else
            //        {
            //            context.Response.Redirect("/Admin/Auth/Login");
            //        }
            //        return;
            //    }
            //}
            else if (area == "vendor" && !path!.Contains("/auth/login"))
            {
                var isLoggedIn = context.Session.GetString("VendorLoggedIn") != null;
                if (!isLoggedIn)
                {
                    var redirectUrl = urlHelper.Action("Login", "Auth", new { area = "Vendor" });

                    if (!string.IsNullOrEmpty(redirectUrl))
                    {
                        context.Response.Redirect(redirectUrl);
                    }
                    else
                    {
                        context.Response.Redirect("/Vendor/Auth/Login");
                    }

                    return;
                }
            }
            
            else if (area == "customer" &&
          !path!.Equals("/customer/auth/login", StringComparison.OrdinalIgnoreCase) &&
          !path.Equals("/customer/auth/verifyotp", StringComparison.OrdinalIgnoreCase))
            {
                var isLoggedIn = context.Session.GetString("CustomerLoggedIn") != null;
                if (!isLoggedIn)
                {
                    var redirectUrl = urlHelper.Action("Login", "Auth", new { area = "Customer" });

                    if (!string.IsNullOrEmpty(redirectUrl))
                    {
                        context.Response.Redirect(redirectUrl);
                    }
                    else
                    {
                        context.Response.Redirect("/Customer/Auth/Login");
                    }
                    return;
                }
            }

            await _next(context);
        }
        private bool IsStaticFileRequest(string path)
        {
            string[] staticFileExtensions = { ".css", ".js", ".jpg", ".jpeg", ".png", ".gif", ".svg", ".ico", ".woff", ".woff2", ".ttf", ".otf", ".apk", ".pdf" };
            return staticFileExtensions.Any(ext => path.EndsWith(ext));
        }
    }
}
