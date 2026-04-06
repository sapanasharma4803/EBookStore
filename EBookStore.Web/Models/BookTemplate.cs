using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EBookStore.Web.Models
{
    [Table("booktemplate")]
    public class BookTemplate
    {
        public int Id { get; set; }

        [Required, MaxLength(200)]
        public string Name { get; set; } = null!;

        // 🔗 Mapped from Parent Category Id
        [Required]
        public int TemplateFormatId { get; set; }

        [ForeignKey(nameof(TemplateFormatId))]
        public Category? TemplateFormatCategory { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
    }
}
