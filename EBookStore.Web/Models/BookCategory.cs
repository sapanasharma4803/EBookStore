using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class BookCategory
    {
        // Join table for many-to-many Books <-> Categories (book can belong to multiple categories/subcategories)

        public int BookCategoryId { get; set; }
        public int BookId { get; set; }
        public Book Book { get; set; } = null!;

        public int CategoryId { get; set; }
        public Category Category { get; set; } = null!;
    }
}
