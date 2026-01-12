using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.DTOs
{
    public class CustomerSignupRequest
    {
        [Required]
        [EmailAddress]
        public string Email { get; set; } = null!;

        [Required]
        [RegularExpression(
            @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).{8,}$",
            ErrorMessage = "Password must be at least 8 characters and contain uppercase, lowercase, and number")]
        public string Password { get; set; } = null!;
    }
}
