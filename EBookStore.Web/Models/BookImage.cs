using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class BookImage
    {
        public int Id { get; set; }
        public int BookId { get; set; }
        public Book Book { get; set; } = null!;

        [MaxLength(500)]
        public string ImageUrl { get; set; } = null!;
        public bool IsCover { get; set; }   // true = main cover
        public int DisplayOrder { get; set; } // for gallery order
        public string? AltText { get; set; }
        public string? ImageType { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
