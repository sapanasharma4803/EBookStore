using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.DTOs
{
    public class Certification
    {
        public int id { get; set; }

        [Required(ErrorMessage = "Certificate title is required")]
        [MaxLength(200)]
        public string? title { get; set; }
        public string? description { get; set; }
        public string? banner_image { get; set; }
        public short is_active { get; set; }

        public ICollection<CertificationImage> certification_images { get; set; }
        = new List<CertificationImage>();
    }

    public class CertificationImage
    {
        public int id { get; set; }
        public int certification_id { get; set; }
        public string? image_url { get; set; }
        public int display_order { get; set; }
        public short is_active { get; set; }

        public Certification certification { get; set; }
    }
}
