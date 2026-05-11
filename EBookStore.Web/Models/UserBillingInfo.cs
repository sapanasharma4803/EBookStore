namespace EBookStore.Web.Models
{
    public class UserBillingInfo
    {
        public string Name { get; set; } = "";
        public string Email { get; set; } = "";
        public string Phone { get; set; } = "";
        public string Address { get; set; } = "";
        public string City { get; set; } = "";
        public string State { get; set; } = "";
        public string ZipCode { get; set; } = "";
        public string Country { get; set; } = "India";
    }

    public class PaymentCreateRequest
    {
        public decimal Amount { get; set; }
        public UserBillingInfo Billing { get; set; } = new();
    }

    public class PaymentCreateResponse
    {
        public string EncRequest { get; set; } = "";
        public string AccessCode { get; set; } = "";
        public string OrderId { get; set; } = "";
    }

    public class PaymentResultResponse
    {
        public string Status { get; set; } = "";
        public string Raw { get; set; } = "";
        public Dictionary<string, string> Data { get; set; } = new();
    }
}
