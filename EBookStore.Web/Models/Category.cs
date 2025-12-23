using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class Category
    {
        [Key]
        public int Id { get; set; }

        [Required, MaxLength(200)]
        public string Name { get; set; } = null!;

        [MaxLength(200)]
        public string? Slug { get; set; }

        // Allows Category -> Subcategory hierarchy by self reference
        public int? ParentCategoryId { get; set; }
        public Category? ParentCategory { get; set; }

        public bool IsActive { get; set; } = true;

        public ICollection<Category> Children { get; set; } = new List<Category>();

        public ICollection<BookCategory> BookCategories { get; set; } = new List<BookCategory>();
    }
}
