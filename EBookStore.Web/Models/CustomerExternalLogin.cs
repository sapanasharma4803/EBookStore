namespace EBookStore.Web.Models
{
    public class CustomerExternalLogin
    {
       
            public int Id { get; set; }

            public int CustomerId { get; set; }
            public Customer Customer { get; set; } = null!;

            public string Provider { get; set; } = null!; // UNIVERSITY, GOOGLE
            public string ProviderUserId { get; set; } = null!;
       
    }
}
