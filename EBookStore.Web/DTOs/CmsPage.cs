using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EBookStore.Web.DTOs
{    
    public class cms_pages
    {
        [Key]
        [Column("page_id")]
        public int PageId { get; set; }

        public string? Title { get; set; }
        public string? Slug { get; set; }
        public string? Content { get; set; }
        public string? Banner_Image { get; set; }
        public string? Figure_Image { get; set; }
        public string? Meta_Title { get; set; }
        public string? Meta_Description { get; set; }
        public string? Meta_Keywords { get; set; }
    }

    public class cms_video_pages
    {
        [Key]        
        public int video_page_id { get; set; }
        
        public string? title { get; set; }
        public string? slug { get; set; }
        public string? banner_image { get; set; }

        public ICollection<cms_videos>? cms_videos { get; set; }
    }

    public class cms_videos
    {
        [Key]
        public int video_id { get; set; }

        public string? video_url { get; set; }
        public string? video_title { get; set; }
        public string? video_heading { get; set; }
        public string? video_details { get; set; }
        public string? upload_date { get; set; }

        public int video_page_id { get; set; }   // FK column

        public cms_video_pages cms_video_pages { get; set; } = null!;
    }
}
