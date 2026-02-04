using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class BookTag
    {
        public int Id { get; set; }

        [Required, MaxLength(100)]
        public string Name { get; set; } = null!;

        public int BookId {  get; set; }
        public Book Book { get; set; } = null!;
    }
}
