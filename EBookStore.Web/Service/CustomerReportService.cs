using DocumentFormat.OpenXml.Wordprocessing;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models.Enum;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class CustomerReportService : ICustomerReportService
    {
        private readonly MyDBContext _context;
        public CustomerReportService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<(List<CustomerReportDto> Items, int Total)> SearchAsync(
            DateTime? fromDate,
            DateTime? toDate,
            string? status,
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.Customers.AsQueryable();

            if (fromDate.HasValue)
                query = query.Where(x => x.CreatedDate >= fromDate.Value);
            if (toDate.HasValue)
                query = query.Where(x => x.CreatedDate <= toDate.Value);
            if (!string.IsNullOrWhiteSpace(status))
            {
                // Parse string to enum
                if (Enum.TryParse<CustomerStatus>(status, true, out var statusEnum))
                {
                    query = query.Where(x => x.Status == statusEnum);
                }
            }
            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(x => x.CustomerName.Contains(search) || x.CustomerEmail.Contains(search));

            int total = await query.CountAsync();

            var items = await query
                .OrderByDescending(x => x.CreatedDate)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(x => new CustomerReportDto
                {
                    CustomerId = x.CustomerId,
                    FullName = x.CustomerName,
                    Email = x.CustomerEmail,
                    MobileNo = x.MobileNumber,
                    RegistrationDate = x.CreatedDate,
                    //TotalOrders = x.Orders.Count,
                    //TotalBooksPurchased = x.Orders.Sum(o => o.OrderItems.Count),
                    //TotalAmountSpent = x.Orders.Sum(o => o.TotalAmount),
                    //LastPurchaseDate = x.Orders.Max(o => (DateTime?)o.OrderDate),
                    Status = x.Status.ToString()
                })
                .ToListAsync();

            return (items, total);
        }

        public async Task<List<CustomerReportDto>> ExportAsync(
            DateTime? fromDate, DateTime? toDate,
            string? status, string? search)
        {
            return await BuildQuery(fromDate, toDate, status, search)
                .ToListAsync();
        }

        private IQueryable<CustomerReportDto> BuildQuery(
            DateTime? fromDate, DateTime? toDate,
            string? status, string? search)
        {
            var query = _context.Customers.AsQueryable();

            if (fromDate.HasValue)
                query = query.Where(x => x.CreatedDate >= fromDate.Value);
            if (toDate.HasValue)
                query = query.Where(x => x.CreatedDate <= toDate.Value);
            if (!string.IsNullOrWhiteSpace(status))
            {
                // Parse string to enum
                if (Enum.TryParse<CustomerStatus>(status, true, out var statusEnum))
                {
                    query = query.Where(x => x.Status == statusEnum);
                }
            }
            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(x => x.CustomerName.Contains(search) || x.CustomerEmail.Contains(search));

            return query
                    .OrderByDescending(x => x.CreatedDate)
                    .Select(x => new CustomerReportDto
                    {
                        CustomerId = x.CustomerId,
                        FullName = x.CustomerName,
                        Email = x.CustomerEmail,
                        MobileNo = x.MobileNumber,
                        RegistrationDate = x.CreatedDate,
                        //TotalOrders = x.Orders.Count,
                        //TotalBooksPurchased = x.Orders.Sum(o => o.OrderItems.Count),
                        //TotalAmountSpent = x.Orders.Sum(o => o.TotalAmount),
                        //LastPurchaseDate = x.Orders.Max(o => (DateTime?)o.OrderDate),
                        Status = x.Status.ToString()
                    });
        }
    }
}
