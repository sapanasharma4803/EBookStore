using EBookStore.Web.Models.Enum;

namespace EBookStore.Web.DTOs
{
    public class DashboardSummaryDto
    {
        public int TotalCustomers { get; set; }
        public int TotalTransactions { get; set; }
        public decimal TotalTransactionValue { get; set; }
        public int TotalBooks { get; set; }

        public List<RevenueChartDto> RevenueHistory { get; set; } = new();
        public List<RecentOrderDto> RecentOrders { get; set; } = new();
    }

    public class RevenueChartDto
    {
        public string Month { get; set; } = string.Empty; // MM-YYYY
        public decimal Amount { get; set; }
    }

    public class RecentOrderDto
    {
        public int OrderId { get; set; }
        public string CustomerName { get; set; } = "";
        public decimal Amount { get; set; }
        public OrderStatus Status { get; set; }
        public DateTime Date { get; set; }
    }

    public class RecentTransactionDto
    {
        public int OrderId { get; set; }
        public string OrderNo { get; set; } = string.Empty;

        public int CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public string CustomerEmail { get; set; } = string.Empty;

        public int BookId { get; set; }
        public decimal Total { get; set; }

        public string Status { get; set; } = string.Empty;
        public DateTime Date { get; set; }
    }

    public class DashboardViewModel
    {
        public DashboardSummaryDto Summary { get; set; } = new();
        public List<RecentTransactionDto> Transactions { get; set; } = new();
        public List<TopSellingBookDto> TopSellingBooks { get; set; } = new();
        public DashboardFilterType ActiveFilter { get; set; }
    }

    public class TopSellingBookDto
    {
        public string BookName { get; set; } = string.Empty;
        public int Quantity { get; set; }
    }

    public class TopBookDto
    {
        public string BookName { get; set; } = "";
        public int Qty { get; set; }
    }

    public enum DashboardFilterType
    {
        All = 0,
        Customers = 1,
        Transactions = 2,
        Books = 3,
        TransactionValue = 4
    }
}
