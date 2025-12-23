using System.Data;

namespace EBookStore.Web.Models
{
    public class UserRole
    {
        public int Id { get; set; }

        // Foreign keys
        public int AdminUserId { get; set; }
        public int RoleId { get; set; }

        // Navigation properties
        public AdminUser? AdminUser { get; set; }
        public Role? Role { get; set; }
    }
}
