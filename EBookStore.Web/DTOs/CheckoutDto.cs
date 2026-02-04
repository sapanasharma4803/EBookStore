using EBookStore.Web.Models;
using EBookStore.Web.Models.Enum;
using System.ComponentModel.DataAnnotations.Schema;

namespace EBookStore.Web.DTOs
{
    [Table("orders")]
    public class Orders
    {
        public int id { get; set; }
        public int user_id { get; set; }
        public decimal total_amount { get; set; }
        public OrderStatus status { get; set; }
        public DateTime CreatedAt {  get; set; }

        public List<Order_Items> items { get; set; } = new();

        //[Column("user_id")]          // 👈 maps to existing DB column
        //public int? AdminUserId { get; set; }
        //public AdminUser AdminUser { get; set; }
        
        public Customer Customer { get; set; }
    }

    [Table("order_items")]
    public class Order_Items
    {
        public int id { get; set; }
        public int order_id { get; set; }
        public int book_id { get; set; }
        public int quantity { get; set; }
        public decimal price { get; set; }

        public Orders order { get; set; }
        public Book book { get; set; }
    }

    public class CheckoutOrderRequestDto
    {
        public int user_id { get; set; }
        public List<CheckoutOrderItemRequestDto> items { get; set; }
    }

    public class CheckoutOrderItemRequestDto
    {
        public int book_id { get; set; }
        public int quantity { get; set; }
        public decimal price { get; set; }
    }    
}
