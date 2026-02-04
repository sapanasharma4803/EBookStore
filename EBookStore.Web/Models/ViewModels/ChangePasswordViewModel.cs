using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models.ViewModels
{
    public class ChangePasswordViewModel : IValidatableObject
    {
        [RegularExpression(@"^\S+$", ErrorMessage = "Password cannot contain whitespace.")]
        public string? CurrentPassword { get; set; }

        [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be between 8 and 100 characters long.")]
        [RegularExpression(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).{8,}$",
            ErrorMessage = "Password must contain at least one uppercase letter, one lowercase letter, and one number.")]
        public string? NewPassword { get; set; }

        [RegularExpression(@"^\S+$", ErrorMessage = "Password cannot contain whitespace.")]
        public string? ConfirmPassword { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            // All empty check
            if (string.IsNullOrWhiteSpace(CurrentPassword) &&
                string.IsNullOrWhiteSpace(NewPassword) &&
                string.IsNullOrWhiteSpace(ConfirmPassword))
            {
                yield return new ValidationResult("All fields are required.", new[] { string.Empty });
                yield break; // stop further checks
            }

            // Individual empty fields
            if (string.IsNullOrWhiteSpace(CurrentPassword))
                yield return new ValidationResult("Current password is required.", new[] { nameof(CurrentPassword) });

            if (string.IsNullOrWhiteSpace(NewPassword))
                yield return new ValidationResult("New password is required.", new[] { nameof(NewPassword) });

            if (string.IsNullOrWhiteSpace(ConfirmPassword))
                yield return new ValidationResult("Confirm password is required.", new[] { nameof(ConfirmPassword) });

            // Match check
            if (!string.IsNullOrWhiteSpace(NewPassword) &&
                !string.IsNullOrWhiteSpace(ConfirmPassword) &&
                NewPassword != ConfirmPassword)
            {
                yield return new ValidationResult("New password and confirm password do not match.", new[] { nameof(ConfirmPassword) });
            }
        }
    }
    public class ChangePasswordAPIModel
    {
        public string Email { get; set; } = string.Empty;
        public string NewPassword { get; set; } = string.Empty;
        public string Otp { get; set; } = string.Empty;
    }

    public class AdminPasswordHistory
    {
        public int Id { get; set; }
        public int AdminUserId { get; set; }
        public string PasswordHash { get; set; }
        public DateTime CreatedOn { get; set; }
    }
}
