using EBookStore.Web.Models.Enum;
using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class CustomerAddress
    {
    }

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
}
