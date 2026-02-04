using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models.Enum;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class SalesReportService : ISalesReportService
    {
        private readonly MyDBContext _context;
        public SalesReportService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<(List<SalesReportDto> Items, int Total)> SearchAsync(
    DateTime? fromDate,
    DateTime? toDate,
    string? orderStatus,
    string? paymentMethod,
    string? customer,
    int page,
    int pageSize)
        {
            var query =
                from o in _context.Orders
                //join c in _context.Customers on o.customer_id equals c.CustomerId
                join oi in _context.Order_Items on o.id equals oi.order_id
                join b in _context.Books on oi.book_id equals b.Id
                select new
                {
                    o,
                    //c,
                    oi,
                    b
                };

            if (!string.IsNullOrWhiteSpace(orderStatus) &&
                Enum.TryParse<OrderStatus>(orderStatus, true, out var statusEnum))
            {
                query = query.Where(x => x.o.status == statusEnum);
            }

            //if (!string.IsNullOrWhiteSpace(customer))
            //{
            //    query = query.Where(x =>
            //        x.c.CustomerName.Contains(customer) ||
            //        x.c.CustomerEmail.Contains(customer));
            //}

            int total = await query.CountAsync();

            var items = await query
                .OrderByDescending(x => x.o.id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(x => new SalesReportDto
                {
                    OrderId = x.o.id,
                    //CustomerName = x.c.CustomerName,
                    //CustomerEmail = x.c.CustomerEmail,
                    BookTitle = x.b.Title,
                    Quantity = x.oi.quantity,
                    UnitPrice = x.oi.price,
                    OrderStatus = x.o.status
                })
                .ToListAsync();

            return (items, total);
        }
    }
}
