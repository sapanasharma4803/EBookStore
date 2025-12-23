using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class WebsiteContent
    {
        public int Id { get; set; }
        public int? ParentId { get; set; }

        [MaxLength(100)]
        public string? PageName { get; set; }

        [MaxLength(255)]
        public string? Title { get; set; }

        [MaxLength(255)]
        public string? SubTitle { get; set; }

        [MaxLength(500)]
        public string? PageImage { get; set; }
        public string? Content { get; set; }

        [MaxLength(1000)]
        public string? MetaTitle { get; set; }

        [MaxLength(1000)]
        public string? MetaDescription { get; set; }

        [MaxLength(500)]
        public string? MetaKeywords { get; set; }

    }
}
