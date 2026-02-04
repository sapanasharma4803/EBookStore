using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Models.Enum;

namespace EBookStore.Web.Service.Interfaces
{
    public interface ITransactionService
    {
        Task<(List<Transaction> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize);
        Task<TransactionDetailsDto?> GetByIdAsync(long id);
        Task<bool> UpdatePaymentStatusAsync(long id, PaymentStatus status);
        Task<bool> UpdateShippingStatusAsync(long id, ShippingStatus status);
    }
}
