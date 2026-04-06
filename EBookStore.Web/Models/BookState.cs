using EBookStore.Web.DTOs;
using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class BookState
    {
        public int Id { get; set; }

        public int BookId { get; set; }
        public Book Book { get; set; } = null!;

        public int StateId { get; set; }
        public States State { get; set; } = null!;

        public int? DistrictId { get; set; }
        public District? District { get; set; }

        [MaxLength(500)]
        public string? ImageUrl { get; set; }

        public bool IsActive { get; set; } = true;
    }

    public class BookAssignVm
    {
        public BookDto Book { get; set; }
        public List<States> States { get; set; }
        public List<District> Districts { get; set; }
    }
}
