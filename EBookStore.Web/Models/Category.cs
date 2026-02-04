using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EBookStore.Web.Models
{
    public class Category
    {
        public int Id { get; set; }

        [Required, MaxLength(200)]
        public string? Name { get; set; } = null!;

        [Required, MaxLength(200)]
        public string? Slug { get; set; } = null!;

        [MaxLength(500)]
        public string? Category_Description { get; set; }

        [MaxLength(200)]
        public string? Category_Image { get; set; }   // ✅ nullable

        [MaxLength(250)]
        public string? Banner_Image { get; set; }     // ✅ nullable

        [MaxLength(50)]
        public string? CategoryType { get; set; }     // ✅ nullable

        public bool IsActive { get; set; }

        public int? ParentCategoryId { get; set; }
        public Category? ParentCategory { get; set; }

        public ICollection<Category> Children { get; set; } = new List<Category>();

        [NotMapped]
        [Required]
        public IFormFile? CategoryImageFile { get; set; }

        [NotMapped]
        [Required]
        public IFormFile? BannerImageFile { get; set; }

        [NotMapped]
        public int Level { get; set; }

        [NotMapped]
        public string DisplayName => $"{new string('—', Level * 2)} {Name}";
    }

    public class CategoryListDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string CategoryType { get; set; } = "";
        public string ParentName { get; set; } = "";
        public string CategoryImage { get; set; } = "";
        public bool IsActive { get; set; }
    }
}
