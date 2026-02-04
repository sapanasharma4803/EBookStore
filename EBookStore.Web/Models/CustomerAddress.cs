using EBookStore.Web.Models.Enum;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EBookStore.Web.Models
{   
    public class CustomerAddress
    {
        public int Id { get; set; }

        public int CustomerId { get; set; }
        public Customer Customer { get; set; } = null!;

        [MaxLength(100)]
        public string AddressLine1 { get; set; } = null!;

        [MaxLength(100)]
        public string? AddressLine2 { get; set; }

        [MaxLength(100)]
        public string City { get; set; } = null!; 

        [MaxLength(100)]
        public string? Region { get; set; }  // Works as State / Province/county 

        [MaxLength(20)]
        public string PostalCode { get; set; } = null!;

        [MaxLength(100)]
        public string Country { get; set; } = "India";
        public bool IsDefault { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
    }

    public class CustomerDeliveryAddress
    {
        public int Id { get; set; }

        public int CustomerId { get; set; }

        [MaxLength(50)]
        public string Label { get; set; } = "Home";

        [MaxLength(500)]
        public string AddressLine { get; set; } = string.Empty;

        public bool IsPrimary { get; set; } = false;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // ✅ FIXED naming
        [ForeignKey(nameof(CustomerId))]
        public Customer Customer { get; set; } = null!;
    }

    public class CustomerDeliveryAddressDto
    {
        public int? Id { get; set; }
        public string Label { get; set; } = "Home";
        public string AddressLine { get; set; } = string.Empty;
        public bool IsPrimary { get; set; }
    }
}
