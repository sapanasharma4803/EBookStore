using EBookStore.Web.Models;

namespace EBookStore.Web.DTOs
{
    //public class CartDto
    //{
    //    public int id { get; set; }
    //    public int user_id {  get; set; }
    //    public int book_id {  get; set; }
    //    public int quantity { get; set; }

    //    public Book Book { get; set; }
    //}

    public class CartResponseDto
    {
        public int id { get; set; }
        public int book_id { get; set; }
        public string title { get; set; }
        public string coverImage { get; set; }
        public decimal price { get; set; }
        public int quantity { get; set; }
    }

    public class AddToCartDto
    {
        public int book_id { get; set; }
        public int quantity { get; set; } = 1;
    }

    public class MergeCartDto
    {
        public int book_id { get; set; }
        public int quantity { get; set; }
    }
}
