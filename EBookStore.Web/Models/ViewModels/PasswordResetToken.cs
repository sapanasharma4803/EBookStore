namespace EBookStore.Web.Models.ViewModels
{
    public class PasswordResetToken
    {
        public int Id { get; set; }

        public string Email { get; set; }

        public string Token { get; set; }

        public DateTime Expiry { get; set; }

        public bool IsUsed { get; set; }
    }
}
