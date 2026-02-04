using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.DTOs
{
    public class FaqDto
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Question is required")]
        [StringLength(500)]
        public string? Question { get; set; }

        [Required(ErrorMessage = "Answer is required")]
        public string? Answer { get; set; }

        public short IsActive { get; set; } = 1;
    }
}
