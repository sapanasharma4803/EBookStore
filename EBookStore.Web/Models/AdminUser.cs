using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EBookStore.Web.Models
{
    public class AdminUser
    {
        public int Id { get; set; }

        [MaxLength(100)]
        public string? FullName { get; set; }

        [MaxLength(15)]
        [RegularExpression(@"^[6-9]\d{9}$",
        ErrorMessage = "Enter a valid 10-digit mobile number")]
        public string? Mobile { get; set; }

        [MaxLength(100)]
        [RegularExpression(@"^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$",
        ErrorMessage = "Please enter a valid email address.")]
        public required string Email { get; set; }


        [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be between 8 and 100 characters long.")]
        [RegularExpression(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)\S{8,}$",
            ErrorMessage = "Password must contain at least one uppercase letter, one lowercase letter, one number, and cannot contain whitespace.")]
        public required string Password { get; set; }

        [NotMapped]
        public string PasswordHash { get; set; } = default!;

        //[MaxLength(500)]
        //public string? Address { get; set; }

        [MaxLength(200)]
        public string? ProfileImage { get; set; }

        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? LastLogin { get; set; }
        public ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();

        public ICollection<AdminUserAddress> adminuseraddresses { get; set; } = new List<AdminUserAddress>();
    }

    public class UpdateAdminProfileDto
    {
        public string FullName { get; set; } = string.Empty;
        public string Mobile { get; set; } = string.Empty;
        public List<AdminAddressDto> Addresses { get; set; } = new();
    }

    public class AdminUserAddress
    {
        public int Id { get; set; }

        public int AdminUserId { get; set; }

        [MaxLength(50)]
        public string Label { get; set; } = "Home"; // Home / Office

        [MaxLength(500)]
        public string AddressLine { get; set; } = string.Empty;

        public bool IsPrimary { get; set; } = false;

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        [ForeignKey(nameof(AdminUserId))]
        public AdminUser AdminUser { get; set; } = null!;
    }

    public class AdminAddressDto
    {
        public int? Id { get; set; }
        public string Label { get; set; } = "Home";
        public string AddressLine { get; set; } = string.Empty;
        public bool IsPrimary { get; set; }
    }
}
