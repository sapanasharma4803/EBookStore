using EBookStore.Web.Models.Enum;

namespace EBookStore.Web.DTOs
{
    public class BookDetailDto
    {
        public int Id { get; set; }
        public string SKU { get; set; } = null!;
        public string Title { get; set; } = null!;
        public string? Description { get; set; }
        public string? Author { get; set; }
        public string? ISBN { get; set; }
        public string? Language { get; set; }
        public int? PageCount { get; set; }
        public decimal? Rating { get; set; }
        public int? TotalReview { get; set; }
        public string? Slug { get; set; }

        public List<BookImageDto> Images { get; set; } = [];
        public List<BookPriceDto> Prices { get; set; } = [];
        public List<string> Categories { get; set; } = [];
        public List<string> Tags { get; set; } = [];
    }

    public class BookImageDto
    {
        public int Id { get; set; }
        public string ImageUrl { get; set; } = null!;
        public bool IsCover { get; set; }
        public int DisplayOrder { get; set; }
    }

    public class BookPriceDto
    {
        public int Id { get; set; }
        public FormatType? BookType { get; set; }   // ✅ nullable
        public Currency? Currency { get; set; }
        public decimal Price { get; set; }
        public decimal? SalePrice { get; set; }
    }
}
