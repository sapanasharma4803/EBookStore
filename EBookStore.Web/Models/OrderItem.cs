using EBookStore.Web.Models.Enum;
using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class OrderItem
    {
        public int Id { get; set; }
        public long TransactionId { get; set; }
        public Transaction Transaction { get; set; }
        public int BookId { get; set; }
        public Book Book { get; set; }

        public string ItemTitle { get; set; }
        public string ProductImageUrl { get; set; }

        [MaxLength(200)]
        public string SKU { get; set; }

        [MaxLength(100)]
        public string ISBN { get; set; }
        public string AuthorName { get; set; }

        [MaxLength(100)]
        public string Edition { get; set; }

        public decimal UnitPrice { get; set; }
        public int Quantity { get; set; }
        public FormatType FormatType { get; set; } = FormatType.None;      // Physical / EbookRead / EbookDownload
        public Currency Currency { get; set; } = Currency.INR;
        public decimal TotalPrice { get; set; }      // UnitPrice * Quantity

        // Physical book fields (nullable)
        public decimal? WeightInGrams { get; set; }
        public bool? RequiresShipping { get; set; }

        // Digital access info (nullable)
        public string? DownloadUrl { get; set; }
        public DateTime? DownloadExpiryDate { get; set; }
        public int? MaxDownloadCount { get; set; }
        public int? DownloadUsedCount { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}
