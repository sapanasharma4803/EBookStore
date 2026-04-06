using EBookStore.Web.Models;
using EBookStore.Web.Models.Enum;
using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.DTOs
{
    public class BookListDto
    {
        public int Id { get; set; }
        public string Title { get; set; } = null!;
        public string? Slug { get; set; }
        public string? Author { get; set; }
        public decimal? Price { get; set; }
        public decimal? SalePrice { get; set; }
        public string? CoverImage { get; set; }
        public decimal? Rating { get; set; }
    }

    public class BookDto
    {
        public int Id { get; set; }

        [Required, MaxLength(100)]
        public string SKU { get; set; } = null!;

        [Required, MaxLength(500)]
        public string Title { get; set; } = null!;

        [MaxLength(3000)]
        public string? Description { get; set; }

        [Required(ErrorMessage = "Please select an author")]
        [Range(1, int.MaxValue, ErrorMessage = "Please select an author")]
        public int? AuthorId { get; set; }

        public string? AuthorName { get; set; }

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

        public bool IsActive { get; set; }

        [Required]
        [MinLength(1, ErrorMessage = "Please select at least one category")]
        public List<int> CategoryIds { get; set; } = new();

        public string? CategoryNames { get; set; }

        // Images
        public string? BannerImageUrl { get; set; }

        public List<string> Tags { get; set; } = new(); // Just tag names
        
        [MinLength(1, ErrorMessage = "Please add at least one price")]
        public List<BookPriceDto> Prices { get; set; } = new();

        public List<BookImageDto>? Images { get; set; }
        public List<BookStateDto> BookStates { get; set; } = new();
    }

    public class CategoryTreeDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int? ParentId { get; set; }
        public List<CategoryTreeDto> Children { get; set; } = new();
    }
   
    public class BookTagMapping
    {
        public int BookId { get; set; }
        public Book Book { get; set; } = null!;

        public int TagId { get; set; }
        public BookTag Tag { get; set; } = null!;
    }
}
