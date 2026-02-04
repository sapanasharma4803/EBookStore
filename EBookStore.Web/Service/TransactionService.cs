using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Models.Enum;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class TransactionService : ITransactionService
    {
        private readonly MyDBContext _context;

        public TransactionService(MyDBContext context)
        {
            _context = context;
        }

        // =============================
        // LIST WITH SEARCH + PAGINATION
        // =============================
        public async Task<(List<Transaction> Items, int Total)> SearchAsync(
            string? search,
            int page,
            int pageSize)
        {
            var query = _context.Transactions.AsQueryable();

            if (!string.IsNullOrEmpty(search))
            {
                query = query.Where(x =>
                    x.InvoiceId.Contains(search) ||
                    x.CustomerName.Contains(search) ||
                    x.CustomerPhone.Contains(search));
            }

            int total = await query.CountAsync();

            var items = await query
                .OrderByDescending(x => x.CreateDate)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(x => new Transaction
                {
                    TransactionId = x.TransactionId,
                    InvoiceId = x.InvoiceId,
                    CustomerName = x.CustomerName + " " + x.LastName,
                    CustomerPhone = x.TcountryCode + " " + x.CustomerPhone,
                    GrandTotal = x.GrandTotal,
                    PaymentMethod = x.PaymentMethod,
                    PaymentStatus = x.PaymentStatus,
                    ShippingStatus = x.ShippingStatus,
                    CreateDate = x.CreateDate
                })
                .ToListAsync();

            return (items, total);
        }

        // =============================
        // GET DETAILS OF SINGLE TRANSACTION
        // =============================
        public async Task<TransactionDetailsDto?> GetByIdAsync(long id)
        {
            return await _context.Transactions
                .Where(x => x.TransactionId == id)
                .Select(x => new TransactionDetailsDto
                {
                    TransactionId = x.TransactionId,
                    InvoiceId = x.InvoiceId,
                    CustomerName = x.CustomerName + " " + x.LastName,
                    Email = x.CustomerEmail,
                    Phone = x.TcountryCode + " " + x.CustomerPhone,
                    BillAmount = x.BillAmount,
                    DiscountAmount = x.DiscountAmount,
                    BillTaxAmount = x.BillTaxAmount,
                    ShippingAmount = x.ShippingAmount,
                    GrandTotal = x.GrandTotal,
                    PaymentMethod = x.PaymentMethod,
                    PaymentStatus = x.PaymentStatus,
                    ShippingStatus = x.ShippingStatus,
                    CreateDate = x.CreateDate,
                    Notes = x.Notes
                })
                .FirstOrDefaultAsync();
        }

        // =============================
        // UPDATE PAYMENT STATUS
        // =============================
        public async Task<bool> UpdatePaymentStatusAsync(long id, PaymentStatus status)
        {
            var transaction = await _context.Transactions.FindAsync(id);
            if (transaction == null)
                return false;

            transaction.PaymentStatus = status;
            await _context.SaveChangesAsync();
            return true;
        }

        // =============================
        // UPDATE SHIPPING STATUS
        // =============================
        public async Task<bool> UpdateShippingStatusAsync(long id, ShippingStatus status)
        {
            var transaction = await _context.Transactions.FindAsync(id);
            if (transaction == null)
                return false;

            transaction.ShippingStatus = status;
            await _context.SaveChangesAsync();
            return true;
        }
    }
}
