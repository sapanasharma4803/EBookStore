using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class ParlimentryConstituency
    {
        public int Id { get; set; }

        [MaxLength(100)]
        public string Name { get; set; } = null!;

        [MaxLength(10)]
        public string Code { get; set; } = null!;

        public bool IsActive { get; set; } = true;

        // Foreign Key
        public int StatesId { get; set; }

        // Navigation
        public States States { get; set; } = null!;

        public ICollection<AssemblyConstituency> AssemblyConstituencies { get; set; }
    = new List<AssemblyConstituency>();
    }
}
