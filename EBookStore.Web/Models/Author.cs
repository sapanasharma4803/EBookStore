using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EBookStore.Web.Models
{
    public class Author
    {
        public int id { get; set; }

        [Required(ErrorMessage = "Author name is required")]
        [MaxLength(150)]
        public string? name { get; set; }
        public string? content { get; set; }
        public string? profile_image { get; set; }
        public short IsActive { get; set; }

        [NotMapped]
        public IFormFile? ProfileImageFile { get; set; } // For file upload
        public ICollection<Book> Books { get; set; } = new List<Book>();
    }
}
