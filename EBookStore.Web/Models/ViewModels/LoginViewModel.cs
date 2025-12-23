using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models.ViewModels
{
    public class LoginViewModel
    {
        [Required(ErrorMessage = "Username is required.")]
        [StringLength(100, MinimumLength = 3, ErrorMessage = "Username must be between 3 and 100 characters long.")]
        [RegularExpression(@"^\S+$", ErrorMessage = "Username cannot contain whitespace.")]
        public string? Username { get; set; }

        [Required(ErrorMessage = "Password is required.")]
        // [MinLength(8, ErrorMessage = "Password must be at least 8 characters long.")]
        // [MaxLength(128, ErrorMessage = "Password cannot exceed 128 characters long.")]
        [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be between 8 and 100 characters long.")]
        [RegularExpression(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)\S{8,}$",
            ErrorMessage = "Password must contain at least one uppercase letter, one lowercase letter, one number, and cannot contain whitespace.")]
        public string? Password { get; set; }

        public bool RememberMe { get; set; }
    }
}
