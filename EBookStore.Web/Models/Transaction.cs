using EBookStore.Web.Models.Enum;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EBookStore.Web.Models
{
    public class Transaction
    {
        public long TransactionId { get; set; }

        [MaxLength(50)]
        public string uID { get; set; } = Guid.NewGuid().ToString("N");

        [MaxLength(20)]
        public string InvoiceId { get; set; } = string.Empty;

        [MaxLength(100)]
        public string CustomerName { get; set; } = string.Empty;

        [MaxLength(100)]
        public string LastName { get; set; } = string.Empty;

        [MaxLength(100)]
        public string CustomerEmail { get; set; } = string.Empty;

        [MaxLength(5)]
        public string TcountryCode { get; set; } = "+91";

        [MaxLength(15)]
        public string CustomerPhone { get; set; } = string.Empty;

        [MaxLength(3)]
        public string CurrencyCode { get; set; } = ""; // Default  --Symbol

        public Currency Currency { get; set; }

        [Column(TypeName = "decimal(10,2)")]
        public decimal BillAmount { get; set; }

        [MaxLength(3)]
        public string PromoCode { get; set; } = ""; // Default

        [Column(TypeName = "decimal(10,2)")]
        public decimal DiscountPercent { get; set; }

        [Column(TypeName = "decimal(10,2)")]
        public decimal DiscountAmount { get; set; }  // Discount on subtotal (billamount) , then VAT, then service charge

        [Column(TypeName = "decimal(10,2)")]
        public decimal BillTaxPercent { get; set; } // GST if any

        [Column(TypeName = "decimal(10,2)")]
        public decimal BillTaxAmount { get; set; } // GST if any

        [Column(TypeName = "decimal(10,2)")]
        public decimal ShippingAmount { get; set; } // Shipping Amount if any

        [Column(TypeName = "decimal(10,2)")]
        public decimal GrandTotal { get; set; }


        [MaxLength(1000)]
        public string Notes { get; set; } = string.Empty;

        public DateTime CreateDate { get; set; } = DateTime.Now;

        public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.None;

        public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Pending; // Payment Status
        public ShippingStatus ShippingStatus { get; set; } = ShippingStatus.Pending;

        public int ReturnedInvoiceId { get; set; }
        public int? CustomerId { get; set; }
        public Customer? Customer { get; set; }

    }
}
