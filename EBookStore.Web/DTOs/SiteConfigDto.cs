namespace EBookStore.Web.DTOs
{
    public class SiteConfigDto
    {
        public string SiteName { get; set; } = null!;
        public string LogoUrl { get; set; } = null!;
        public string FaviconUrl { get; set; } = null!;
        public string CurrencyCode { get; set; } = null!;
    }
}
