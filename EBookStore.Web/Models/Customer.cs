using EBookStore.Web.Models.Enum;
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
        public string? MobileNumber { get; set; }

        [MaxLength(20)]
        public string? Gender { get; set; }

        public DateTime? DOB { get; set; }

        [MaxLength(100)]
        public string? Nationality { get; set; }

        [MaxLength(200)]
        public string? ProfileImage { get; set; }

        public CustomerStatus Status { get; set; } = CustomerStatus.Active;

        public CustomerType CustomerType { get; set; } = CustomerType.General;

        public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
        public DateTime? LastLogin { get; set; }

        public ICollection<Transaction> Transactions { get; set; } = new List<Transaction>();

        // ✅ FIXED: initialized
        public ICollection<CustomerDeliveryAddress> customerdeliveryaddresses { get; set; }
            = new List<CustomerDeliveryAddress>();
    }

    public class UpdateCustomerProfileDto
    {
        public string CustomerName { get; set; } = string.Empty;
        public string MobileNumber { get; set; } = string.Empty;
        public List<CustomerDeliveryAddressDto> Addresses { get; set; } = new();
    }
}
