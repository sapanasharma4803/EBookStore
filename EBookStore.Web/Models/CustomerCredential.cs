namespace EBookStore.Web.Models
{
    public class CustomerCredential
    {
        public int Id { get; set; }

        public int CustomerId { get; set; }
        public Customer Customer { get; set; } = null!;

        public string PasswordHash { get; set; } = null!;
        public bool IsLocked { get; set; }
    }
}
