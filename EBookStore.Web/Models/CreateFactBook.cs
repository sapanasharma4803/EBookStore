using DocumentFormat.OpenXml.Office2010.Excel;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EBookStore.Web.Models
{
    [Table("createfactbook")]
    public class CreateFactBook
    {
        public int Id { get; set; }

        [Required]
        public int StateId { get; set; }
        public States? State { get; set; }

        [Required]
        public int DistrictId { get; set; }
        public District? District { get; set; }

        [Required]
        public int TemplateFormatId { get; set; }
        public BookTemplate? TemplateFormat { get; set; }

        public string? UploadExcelUrl { get; set; }
        public string? UploadImageUrl { get; set; }
        public string? UploadPdfUrl { get; set; }
        public string? GeneratedHtmlUrl { get; set; }

        public string? Version { get; set; }
        public DateTime? CreateDate { get; set; } = DateTime.Now;

        public virtual List<CreateFactBookDetails> CreateFactBookDetails { get; set; }
                = new List<CreateFactBookDetails>();

        [NotMapped]
        public List<IFormFile>? ExcelFiles { get; set; }

        [NotMapped]
        public IFormFile? ImageFile { get; set; }
    }

    [Table("createfactbookdetails")]
    public class CreateFactBookDetails
    {
        public int Id { get; set; }
        public int FactbookId { get; set; }
        public string? FolderName { get; set; }
        public string? Sub_Content { get; set; }
        public string? UploadFileName { get; set; }
        public string? UploadExcelUrl { get; set; }
        public string? UploadDocUrl {  get; set; }
        public string? UploadExcelData { get; set; }
        public string? UploadTextData { get; set; }
        public string? UploadImageData { get; set; }

        [ForeignKey("FactbookId")]
        public virtual CreateFactBook CreateFactBook { get; set; }
    }

    [Table("bookcontentmatrix")]
    public class BookContentMatrix
    {
        [Key]
        public int Id { get; set; }

        public string? Chapter { get; set; }
        public string? Sub_Content { get; set; }
        public string? Details { get; set; }
        public string? Content_Type { get; set; }

        public string? Text { get; set; }
        public string? Table { get; set; }
        public string? Graph { get; set; }
        public string? Graph_Remark { get; set; }
        public string? Image { get; set; }

        public string? Data_Nature { get; set; }
        public string? Folder { get; set; }
        public string? Excel_Sheet { get; set; }

        public string? Remarks1 { get; set; }
        public string? Remarks2 { get; set; }
        public string? Remarks3 { get; set; }

        public int DisplayOrder { get; set; }
    }

    public class FactBookRenderVM
    {
        public int Id { get; set; }
        public string Chapter { get; set; }
        public string SubContent { get; set; }
        public string ContentType { get; set; }
        public string Folder { get; set; }

        public string? ExcelData { get; set; }
        public string? TextData { get; set; }
        public string? ImageData { get; set; }

        public int PageNo { get; set; }
        public DateTime CreatedDate { get; set; }
    }

    public class FactBookCoverVM
    {
        public string StateName { get; set; }
        public string DistrictName { get; set; }
        public string CoverImagePath { get; set; }
        public string MapImagePath { get; set; }
        public string MonthYear { get; set; }
    }

    public class FactBookPageVM
    {
        public FactBookCoverVM Cover { get; set; }
        public List<FactBookRenderVM> Items { get; set; }
    }
}
