using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{      
    public interface IPaymentService
    {
        string CreateEncryptedRequest(decimal amount, string orderId, UserBillingInfo billing);
        string Decrypt(string cipherText);
    }
}
