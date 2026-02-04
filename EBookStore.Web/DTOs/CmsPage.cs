using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EBookStore.Web.DTOs
{    
    public class cms_pages
    {
        [Key]
        [Column("page_id")]
        public int PageId { get; set; }

        [Required(ErrorMessage = "Page is required")]
        public string Title { get; set; } = null!;

        [Required(ErrorMessage = "Page is required")]
        public string Slug { get; set; } = null!;

        [Required(ErrorMessage = "Content is required")]
        public string Content { get; set; } = null!;

        public string? Banner_Image { get; set; }
        public string? Figure_Image { get; set; }

        [NotMapped]
        [Required(ErrorMessage = "Banner image is required")]
        public IFormFile? BannerFile { get; set; }

        [NotMapped]
        [Required(ErrorMessage = "Figure image is required")]
        public IFormFile? FigureFile { get; set; }

        public string? Meta_Title { get; set; }
        public string? Meta_Description { get; set; }
        public string? Meta_Keywords { get; set; }
    }

    public class cms_video_pages
    {
        [Key]
        public int video_page_id { get; set; }

        [NotMapped]
        public string? title { get; set; } // e.g., "Tutorials"

        [Required]
        public string slug { get; set; } = null!;  // e.g., "tutorials"

        public string? banner_image { get; set; }

        public List<cms_videos> cms_videos { get; set; } = new List<cms_videos>();
    }

    public class cms_videos
    {
        [Key]
        public int video_id { get; set; }

        [Required]
        public string video_url { get; set; } = null!;

        public string? video_title { get; set; }
        public string? video_heading { get; set; }
        public string? video_details { get; set; }

        [NotMapped]
        public string? upload_date { get; set; }

        public int video_page_id { get; set; } // FK only
    }
}
