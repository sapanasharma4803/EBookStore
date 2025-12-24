using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class Book
    {
        public int Id { get; set; }

        [Required, MaxLength(100)]
        public string? SKU { get; set; }

        [Required, MaxLength(500)]
        public string Title { get; set; } = null!;

        [MaxLength(3000)]
        public string? Description { get; set; }

        [MaxLength(200)]
        public string? Author { get; set; }

        [MaxLength(100)]
        public string? ISBN { get; set; }

        [MaxLength(100)]
        public string? Edition { get; set; }

        public DateTime? PublishedOn { get; set; }

        public int? PublishedYear { get; set; }

        [MaxLength(100)]
        public string? Language { get; set; }

        public int? PageCount { get; set; }

        // SEO-friendly slug
        [MaxLength(250)]
        public string? Slug { get; set; }

        public decimal? WeightInGrams { get; set; }
        // Generic metadata tags
        public ICollection<BookTag> Tags { get; set; } = new List<BookTag>();

        // many-to-many with Category via join table
        public ICollection<BookCategory> BookCategories { get; set; } = new List<BookCategory>();

        public ICollection<BookPrice> Prices { get; set; } = new List<BookPrice>();

        public ICollection<BookImage> Images { get; set; } = new List<BookImage>();
        public decimal? Rating { get; set; }

        public int? TotalReview { get; set; }
        // Admin flags
        public bool IsActive { get; set; } = true;
        public bool IsRestricted { get; set; } = false; // e.g., DRM / age restricted
    }
}
