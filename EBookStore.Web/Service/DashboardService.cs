using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using DinkToPdf;
using DinkToPdf.Contracts;

namespace EBookStore.Web.Service
{
    public class DashboardService : IDashboardService
    {
        private readonly MyDBContext _context;

        public DashboardService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<DashboardViewModel> GetDashboardAsync(DashboardFilterType filter)
        {
            var vm = new DashboardViewModel
            {
                ActiveFilter = filter
            };

            // ---------------- SUMMARY ----------------
            vm.Summary.TotalCustomers = await _context.Customers.CountAsync();
            vm.Summary.TotalTransactions = await _context.Orders.CountAsync();
            vm.Summary.TotalTransactionValue =
                await _context.Orders.SumAsync(o => (decimal?)o.total_amount) ?? 0;
            vm.Summary.TotalBooks = await _context.Books.CountAsync();

            // ---------------- REVENUE CHART ----------------
            var revenueRaw = await _context.Orders
                .AsNoTracking()
                .GroupBy(o => new { o.CreatedAt.Year, o.CreatedAt.Month })
                .Select(g => new
                {
                    g.Key.Year,
                    g.Key.Month,
                    Amount = g.Sum(x => x.total_amount)
                })
                .OrderBy(x => x.Year)
                .ThenBy(x => x.Month)
                .ToListAsync();

            vm.Summary.RevenueHistory = revenueRaw
                .Select(x => new RevenueChartDto
                {
                    Month = $"{x.Month:D2}-{x.Year}",
                    Amount = x.Amount
                })
                .ToList();

            // ---------------- TOP SELLING BOOKS ----------------
            vm.TopSellingBooks = await _context.OrderItems
                .Include(i => i.Book)
                .GroupBy(i => i.Book.Title)
                .Select(g => new TopSellingBookDto
                {
                    BookName = g.Key,
                    Quantity = g.Sum(x => x.Quantity)
                })
                .OrderByDescending(x => x.Quantity)
                .Take(5)
                .ToListAsync();

            // ---------------- TRANSACTIONS (FILTERED) ----------------
            var query = _context.Orders
                .Include(o => o.Customer)
                .Include(o => o.items)
                .AsQueryable();

            switch (filter)
            {
                case DashboardFilterType.Customers:
                    query = query.Where(o => o.user_id > 0);
                    break;

                case DashboardFilterType.TransactionValue:
                    query = query.Where(o => o.total_amount > 0);
                    break;

                case DashboardFilterType.Transactions:
                    // default transactions view
                    break;

                case DashboardFilterType.Books:
                    query = query.Where(o => o.items.Any());
                    break;
            }

            // ---------------- MAP TO DTO ----------------
            vm.Transactions = query
                .OrderByDescending(o => o.CreatedAt)
                .Take(10)
                .AsEnumerable() // <-- switch to in-memory to fix EF translation issues
                .Select(o => new RecentTransactionDto
                {
                    OrderId = o.id,
                    OrderNo = o.id.ToString(),
                    CustomerId = o.Customer != null ? o.Customer.CustomerId : 0,
                    CustomerName = o.Customer != null ? o.Customer.CustomerName : "",
                    CustomerEmail = o.Customer != null ? o.Customer.CustomerEmail : "",
                    //BookId = o.items != null && o.items.Any() ? o.items.First().book_id : 0,
                    Total = o.total_amount,
                    Status = o.status.ToString(),
                    Date = o.CreatedAt
                })
                .ToList();

            return vm;
        }

        public async Task<List<RevenueChartDto>> GetRevenueByRangeAsync(string range)
        {
            var orders = _context.Orders.AsNoTracking();

            if (range == "Daily")
            {
                return await orders
                    .GroupBy(o => o.CreatedAt.Date)
                    .Select(g => new RevenueChartDto
                    {
                        Month = g.Key.ToString("dd MMM"),
                        Amount = g.Sum(x => x.total_amount)
                    })
                    .OrderBy(x => x.Month)
                    .ToListAsync();
            }

            if (range == "Weekly")
            {
                return await orders
                    .GroupBy(o => EF.Functions.DateDiffWeek(DateTime.MinValue, o.CreatedAt))
                    .Select(g => new RevenueChartDto
                    {
                        Month = "Week " + g.Key,
                        Amount = g.Sum(x => x.total_amount)
                    })
                    .ToListAsync();
            }

            // Monthly (default)
            return await orders
                .GroupBy(o => new { o.CreatedAt.Year, o.CreatedAt.Month })
                .Select(g => new RevenueChartDto
                {
                    Month = $"{g.Key.Month:D2}-{g.Key.Year}",
                    Amount = g.Sum(x => x.total_amount)
                })
                .OrderBy(x => x.Month)
                .ToListAsync();
        }

        public byte[] ExportDashboardExcel()
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;

            using var package = new ExcelPackage();
            var sheet = package.Workbook.Worksheets.Add("Dashboard");

            sheet.Cells[1, 1].Value = "Order No";
            sheet.Cells[1, 2].Value = "Customer";
            sheet.Cells[1, 3].Value = "Amount";
            sheet.Cells[1, 4].Value = "Date";

            int row = 2;
            foreach (var o in _context.Orders.Include(o => o.Customer))
            {
                sheet.Cells[row, 1].Value = o.id;
                sheet.Cells[row, 2].Value = o.Customer.CustomerName;
                sheet.Cells[row, 3].Value = o.total_amount;
                sheet.Cells[row, 4].Value = o.CreatedAt.ToString("dd/MM/yyyy");
                row++;
            }

            sheet.Cells.AutoFitColumns();
            return package.GetAsByteArray();
        }

        public byte[] ExportDashboardPdf()
        {
            var html = @"
                        <h2 style='text-align:center'>Dashboard Report</h2>
                        <table border='1' width='100%' cellspacing='0' cellpadding='5'>
                        <tr>
                            <th>Order</th>
                            <th>Customer</th>
                            <th>Amount</th>
                            <th>Date</th>
                        </tr>";

            foreach (var o in _context.Orders.Include(x => x.Customer))
            {
                html += @"<tr>
                            <td>{o.id}</td>       
                            <td>{o.Customer.CustomerName}</td>        
                            <td>{o.total_amount}</td>        
                            <td>{o.CreatedAt:dd/MM/yyyy}</td>        
                         </tr>";
            }

            html += "</table>";

            var converter = new SynchronizedConverter(new PdfTools());

            var doc = new HtmlToPdfDocument
            {
                GlobalSettings = { PaperSize = PaperKind.A4 },
                Objects =
                {
                    new ObjectSettings { HtmlContent = html }
                }
            };

            return converter.Convert(doc);
        }

        public async Task<List<RevenueChartDto>> GetRevenueTrendAsync(string range)
        {
            var query = _context.Orders.AsNoTracking();

            if (range == "Daily")
            {
                return await query
                    .GroupBy(o => o.CreatedAt.Date)
                    .Select(g => new RevenueChartDto
                    {
                        Month = g.Key.ToString("dd MMM"),
                        Amount = g.Sum(x => x.total_amount)
                    }).ToListAsync();
            }

            if (range == "Weekly")
            {
                return await query
                    .GroupBy(o => EF.Functions.DateDiffWeek(DateTime.MinValue, o.CreatedAt))
                    .Select(g => new RevenueChartDto
                    {
                        Month = "Week " + g.Key,
                        Amount = g.Sum(x => x.total_amount)
                    }).ToListAsync();
            }

            return await query
                .GroupBy(o => new { o.CreatedAt.Year, o.CreatedAt.Month })
                .Select(g => new RevenueChartDto
                {
                    Month = $"{g.Key.Month:D2}-{g.Key.Year}",
                    Amount = g.Sum(x => x.total_amount)
                }).ToListAsync();
        }

        public async Task<List<TopBookDto>> GetTopSellingBooksAsync()
        {
            return await _context.OrderItems
                .Include(i => i.Book)
                .GroupBy(i => i.Book.Title)
                .Select(g => new TopBookDto
                {
                    BookName = g.Key,
                    Qty = g.Sum(x => x.Quantity)
                })
                .OrderByDescending(x => x.Qty)
                .Take(5)
                .ToListAsync();
        }
    }
}
