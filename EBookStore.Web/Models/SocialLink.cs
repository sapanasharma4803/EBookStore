using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class SocialLink
    {
        public int Id { get; set; }

        [MaxLength(255)]
        public string? Name { get; set; }

        [MaxLength(500)]
        public string? Url { get; set; }
        public int Priority { get; set; } = 1;
        public bool? Status { get; set; } = true;
    }
}
