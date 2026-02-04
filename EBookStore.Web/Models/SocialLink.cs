using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class SocialLink
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Name is required.")]
        [MaxLength(255)]
        public string? Name { get; set; }

        [Required(ErrorMessage = "URL is required.")]
        [MaxLength(500)]
        [Url(ErrorMessage = "Please enter a valid URL.")]
        public string? Url { get; set; }

        [Range(1, 100, ErrorMessage = "Priority must be between 1 and 100.")]
        public int Priority { get; set; } = 1;

        public bool? Status { get; set; } = true;
    }
}
