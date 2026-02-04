using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;
using System;

namespace EBookStore.Web.Service
{
    public class SiteSettingService : ISiteSettingService
    {
        private readonly MyDBContext _context;
        private readonly string _webUrl;

        public SiteSettingService(MyDBContext context, IConfiguration config)
        {
            _context = context;
            _webUrl = config["WebSettings:WebUrl"]?.TrimEnd('/') + "/upload/web" ?? "";
        }

        public async Task<SiteConfigDto?> GetActiveAsync()
        {
            var site = await _context.WebsiteSettings
            .Select(x => new SiteConfigDto
            {
                SiteName = x.StoreName,
                LogoUrl = !string.IsNullOrEmpty(x.Logo) ? $"{_webUrl}/{x.Logo}" : string.Empty,
                FaviconUrl = !string.IsNullOrEmpty(x.Favicon) ? $"{_webUrl}/{x.Favicon}" : string.Empty,
                CurrencyCode = "INR"
            })
            .FirstOrDefaultAsync();

            return site;
        }

    }
}
