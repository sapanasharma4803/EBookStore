using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class Customer
    {
        public int CustomerId { get; set; }

        [MaxLength(100)]
        public string? CustomerName { get; set; }

        [MaxLength(100)]
        public string? LastName { get; set; }

        [MaxLength(100)]
        public string? CustomerEmail { get; set; }
        public bool IsEmailVerified { get; set; } = false;

        [MaxLength(5)]
        public string TcountryCode { get; set; } = "+91";

        [MaxLength(15)]
        public required string MobileNumber { get; set; }

        [MaxLength(20)]
        public string? Gender { get; set; }
        public DateTime? DOB { get; set; }

        [MaxLength(100)]
        public string? Nationality { get; set; }

        public int Status { get; set; } = 1;

        public DateTime CreatedDate { get; set; } = DateTime.Now;
        public DateTime LastLogin { get; set; } = DateTime.Now;

        public string? Otp { get; set; }
        public int OtpRetryCount { get; set; } = 0;
        public DateTime? OtpExpiry { get; set; }

        public ICollection<Transaction> Transactions { get; set; } = new List<Transaction>();
    }
}
