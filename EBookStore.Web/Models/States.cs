using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EBookStore.Web.Models
{
    public class States
    {
        public int Id { get; set; }

        [MaxLength(100)]
        public string Name { get; set; } = null!;

        [MaxLength(10)]
        public string Code { get; set; } = null!; 

        public bool IsActive { get; set; } = true;

        [NotMapped]
        public string Slug { get; set; } = null!;

        [NotMapped]
        public string StateImage { get; set; } = null!;

        public string StateMap { get; set; } = null!;

        [NotMapped]
        public int BookCount { get; set; } = 0;

        // Navigation property
        public ICollection<District> Districts { get; set; } = new List<District>();
    }
}
