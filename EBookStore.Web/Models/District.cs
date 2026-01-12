using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class District
    {
        public int Id { get; set; }

        [MaxLength(100)]
        public string Name { get; set; } = null!;

        [MaxLength(10)]
        public string Code { get; set; } = null!;

        public bool IsActive { get; set; } = true;

        // Foreign Key
        public int StateId { get; set; }

        // Navigation property
        public States State { get; set; } = null!;
    }
}
