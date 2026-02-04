using Microsoft.AspNetCore.Mvc.ModelBinding;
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
        [RegularExpression(@"^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$")]
        public string? Email { get; set; } = string.Empty;
        
        [StringLength(100, MinimumLength = 8)]
        [RegularExpression(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)\S{8,}$",
            ErrorMessage = "Password must contain at least one uppercase letter, one lowercase letter, one number, and cannot contain whitespace.")]
        public string? Password { get; set; }

        [NotMapped]
        public string PasswordHash { get; set; } = string.Empty;

        [MaxLength(200)]
        public string? ProfileImage { get; set; }

        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? LastLogin { get; set; }

        [NotMapped]
        public int UserRoleId { get; set; }

        public ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();

        public ICollection<AdminUserAddress> adminuseraddresses { get; set; } = new List<AdminUserAddress>();
        
        [NotMapped]
        public IFormFile? ProfileImageFile { get; set; } // For file upload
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

    public class AdminUserVM
    {
        public int Id { get; set; }
        public string? FullName { get; set; }
        public string Email { get; set; } = string.Empty;
        public string? Mobile { get; set; }
        public string? Password { get; set; }
        public bool IsActive { get; set; }
    }
}
