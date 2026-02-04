using DocumentFormat.OpenXml.Wordprocessing;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class LicensingReportService : ILicensingReportService
    {
        private readonly MyDBContext _context;
        public LicensingReportService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<(List<LibraryLicenseDto> Items, int Total)> SearchAsync(
            string? licenseType,
            string? partner,
            string? status,
            DateTime? fromDate,
            DateTime? toDate,
            int page,
            int pageSize)
        {
            var query = _context.library_licensing.AsQueryable();

            //if (!string.IsNullOrWhiteSpace(licenseType))
            //    query = query.Where(x => x.Type == licenseType);
            if (!string.IsNullOrWhiteSpace(partner))
                query = query.Where(x => x.FullName.Contains(partner));
            //if (!string.IsNullOrWhiteSpace(status))
            //    query = query.Where(x => x.Status == status);
            //if (fromDate.HasValue)
            //    query = query.Where(x => x.StartDate >= fromDate.Value);
            //if (toDate.HasValue)
            //    query = query.Where(x => x.EndDate <= toDate.Value);

            int total = await query.CountAsync();

            var items = await query               
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(x => new LibraryLicenseDto
                {
                    Id = x.Id,
                    FullName = x.FullName,
                    Email = x.Email,
                    Organisation = x.Organisation,
                    Designation = x.Designation,
                    MobileNo = x.MobileNo,
                    Address = x.Address,
                    Query = x.Query
                }).ToListAsync();

            return (items, total);
        }

        public async Task<List<LibraryLicenseDto>> ExportAsync(
            string? licenseType, string? partner, string? status,
            DateTime? fromDate, DateTime? toDate)
        {
            return await BuildQuery(licenseType, partner, status, fromDate, toDate)
                .ToListAsync();
        }

        private IQueryable<LibraryLicenseDto> BuildQuery(
            string? licenseType, string? partner, string? status,
            DateTime? fromDate, DateTime? toDate)
        {
            var query = _context.library_licensing.AsQueryable();

            //if (!string.IsNullOrWhiteSpace(licenseType))
            //    query = query.Where(x => x.Type == licenseType);
            if (!string.IsNullOrWhiteSpace(partner))
                query = query.Where(x => x.FullName.Contains(partner));
            //if (!string.IsNullOrWhiteSpace(status))
            //    query = query.Where(x => x.Status == status);
            //if (fromDate.HasValue)
            //    query = query.Where(x => x.StartDate >= fromDate.Value);
            //if (toDate.HasValue)
            //    query = query.Where(x => x.EndDate <= toDate.Value);

            return query
                    .Select(x => new LibraryLicenseDto
                    {
                        Id = x.Id,
                        FullName = x.FullName,
                        Email = x.Email,
                        Organisation = x.Organisation,
                        Designation = x.Designation,
                        MobileNo = x.MobileNo,
                        Address = x.Address,
                        Query = x.Query
                    });
        }
    }
}
