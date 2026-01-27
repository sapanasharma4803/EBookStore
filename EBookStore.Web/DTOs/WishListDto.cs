using EBookStore.Web.Models;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EBookStore.Web.DTOs
{
    [Table("wishlist")]
    public class Wishlist
    {
        [Key]
        public int id { get; set; }

        public int user_id { get; set; }

        public int book_id { get; set; }

        [ForeignKey(nameof(book_id))]
        public Book Book { get; set; } = null!;
    }

    public class AddWishlistDto
    {
        public int BookId { get; set; }
    }

    public class WishlistResponseDto
    {
        public int Id { get; set; }
        public int BookId { get; set; }
        public string Title { get; set; } = null!;
        public string CoverImage { get; set; } = null!;
        public decimal Price { get; set; }
    }
}
