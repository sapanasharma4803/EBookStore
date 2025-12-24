namespace EBookStore.Web.Models
{
   
    public class BookState
    {
        public int Id { get; set; }
        public int BookId { get; set; }
        public Book Book { get; set; } = null!;

        public int StateId { get; set; }
        public States State { get; set; } = null!;
    }
}
