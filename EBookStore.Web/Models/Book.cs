using EBookStore.Web.DTOs;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EBookStore.Web.Models
{
    public class Book
    {
        public int Id { get; set; }

        [Required, MaxLength(100)]
        public string SKU { get; set; } = null!;

        [Required, MaxLength(500)]
        public string Title { get; set; } = null!;

        [MaxLength(3000)]
        public string? Description { get; set; }

        public int AuthorId { get; set; }
        public Author Author { get; set; } = null!;

        [MaxLength(100)]
        public string? ISBN { get; set; }

        [MaxLength(100)]
        public string? Edition { get; set; }

        public DateTime? PublishedOn { get; set; }
        public int? PublishedYear { get; set; }

        [MaxLength(100)]
        public string? Language { get; set; }

        public int? PageCount { get; set; }
        public decimal? WeightInGrams { get; set; }

        [MaxLength(250)]
        public string? Slug { get; set; }

        public decimal? Rating { get; set; }
        public bool IsActive { get; set; } = true;

        [NotMapped]
        public string? BannerImageUrl { get; set; }

        // Navigation
        public ICollection<BookTag> Tags { get; set; } = new List<BookTag>();
        public ICollection<BookCategory> BookCategories { get; set; } = new List<BookCategory>();
        public ICollection<BookPrice> Prices { get; set; } = new List<BookPrice>();
        public ICollection<BookImage> Images { get; set; } = new List<BookImage>();
        public ICollection<BookState> BookStates { get; set; } = new List<BookState>();
    }
}
