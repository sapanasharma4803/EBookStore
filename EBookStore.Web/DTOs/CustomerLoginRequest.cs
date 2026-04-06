using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.DTOs
{
    public class CustomerLoginRequest
    {
        [Required]
        [EmailAddress]
        public string Email { get; set; } = null!;

        [Required]
        public string Password { get; set; } = null!;
    }
    public class LoginResponse
    {
        public int Id { get; set; }
        public string AccessToken { get; set; } = null!;
        public DateTime ExpiresAt { get; set; }
    }
}
