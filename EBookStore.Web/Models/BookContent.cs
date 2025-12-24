using EBookStore.Web.Models.Enum;
using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class BookContent
    {
        public int Id { get; set; }

        public int BookId { get; set; }
        public Book Book { get; set; } = null!;

        public FormatType BookType { get; set; } // Web / Flip / Print

        [MaxLength(500)]
        public string StoragePath { get; set; } = null!; // PDF or folder path

        [MaxLength(50)]
        public string ContentFormat { get; set; } = null!; // PDF, IMAGE, HTML

        public int? PageCount { get; set; }

        public bool IsEncrypted { get; set; } = true;
    }
}
