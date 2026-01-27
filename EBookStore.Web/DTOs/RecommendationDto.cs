using EBookStore.Web.Models;

namespace EBookStore.Web.DTOs
{
    public class RecommendationDto
    {
        public int id { get; set; }
        public int book_id { get; set; }
        public int recommended_book_id {  get; set; }

        public BookListDto BookList { get; set; } = null!;
        public BookListDto RecommendedBookList { get; set; } = null!;
    }
}
