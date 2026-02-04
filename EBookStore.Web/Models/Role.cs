using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{    
    public class Role
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Role name is required")]
        [MaxLength(100)]
        public string Name { get; set; }


        [MaxLength(1000, ErrorMessage = "Description cannot exceed 1000 characters")]
        public string? Description { get; set; }

        public ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();
    }
}
