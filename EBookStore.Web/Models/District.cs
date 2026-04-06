using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EBookStore.Web.Models
{
    public class District
    {
        public int Id { get; set; }

        [MaxLength(100)]
        public string Name { get; set; } = null!;

        public string? Code { get; set; }   // ✅ MUST BE NULLABLE

        public bool IsActive { get; set; } = true;

        // Foreign Key
        public int StateId { get; set; }

        // Navigation property
        [ForeignKey("StateId")]
        public States State { get; set; } = null!;
    }
}
