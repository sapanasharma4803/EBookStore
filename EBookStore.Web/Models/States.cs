using System.ComponentModel.DataAnnotations;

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
        public string Slug { get; set; } = null!;
        public int BookCount { get; set; }

        // Navigation property
        public ICollection<District> Districts { get; set; } = new List<District>();
    }
}
