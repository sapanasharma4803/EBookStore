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
}
