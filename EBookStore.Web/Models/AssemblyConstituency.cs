using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class AssemblyConstituency
    {
        public int Id { get; set; }

        [MaxLength(100)]
        public string Name { get; set; } = null!;

        [MaxLength(10)]
        public string Code { get; set; } = null!;

        public bool IsActive { get; set; } = true;

        // FK → Parliamentary Constituency
        public int ParlimentryConstituencyId { get; set; }

        public ParlimentryConstituency ParlimentryConstituency { get; set; } = null!;
    }
}
