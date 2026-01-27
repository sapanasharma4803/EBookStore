using EBookStore.Web.Models.Enum;

namespace EBookStore.Web.Models
{
    public class CartItem
    {
        public int CartItemId { get; set; }
        public string? CartSessionId { get; set; }
        public int UserId { get; set; }
        public int BookId { get; set; }
        public Book Book { get; set; }
        public int Quantity { get; set; }
        public Currency Currency { get; set; }
        public decimal PriceAtTime { get; set; }
        public FormatType FormatType { get; set; } = FormatType.None;   // Ebook / Physical / ReadOnly / Download
    }

}
