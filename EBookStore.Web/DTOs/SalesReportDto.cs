using EBookStore.Web.Models.Enum;

namespace EBookStore.Web.DTOs
{
    public class SalesReportDto
    {
        public long OrderId { get; set; }
        public DateTime OrderDate { get; set; }

        public string CustomerName { get; set; }
        public string CustomerEmail { get; set; }

        public string BookTitle { get; set; }
        public int Quantity { get; set; }

        public decimal UnitPrice { get; set; }
        public decimal Discount { get; set; }
        public decimal Tax { get; set; }
        public decimal TotalAmount { get; set; }

        public string PaymentMethod { get; set; }
        public OrderStatus OrderStatus { get; set; }
    }
    public class CustomerReportDto
    {
        public long CustomerId { get; set; }

        public string FullName { get; set; }
        public string Email { get; set; }
        public string MobileNo { get; set; }

        public DateTime RegistrationDate { get; set; }

        public int TotalOrders { get; set; }
        public int TotalBooksPurchased { get; set; }
        public decimal TotalAmountSpent { get; set; }

        public DateTime? LastPurchaseDate { get; set; }
        public string Status { get; set; }
    }
    public class BookPerformanceReportDto
    {
        public long BookId { get; set; }

        public string BookTitle { get; set; }
        public string ISBN { get; set; }

        public string Author { get; set; }
        public string Category { get; set; }

        public decimal Price { get; set; }

        public int TotalUnitsSold { get; set; }
        public decimal TotalRevenue { get; set; }

        public decimal AverageRating { get; set; }
        public int TotalReviews { get; set; }

        public string LicensingType { get; set; }
    }
    public class LicensingReportDto
    {
        public long LicenseId { get; set; }

        public string BookTitle { get; set; }
        public string LicenseType { get; set; }

        public string AcademicPartner { get; set; }

        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }

        public int MaxUsers { get; set; }
        public int UsedUsers { get; set; }

        public string LicenseStatus { get; set; }
        public decimal Revenue { get; set; }
    }
}
