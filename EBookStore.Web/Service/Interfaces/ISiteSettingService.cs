using EBookStore.Web.DTOs;

namespace EBookStore.Web.Service.Interfaces
{
    public interface ISiteSettingService
    {
        Task<SiteConfigDto?> GetActiveAsync();
    }
}
