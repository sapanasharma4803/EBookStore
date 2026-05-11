using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EBookStore.Web.Models
{
    [Table("pdf_render_blocks")]
    public class PdfRenderBlock
    {
        public int Id { get; set; }
        [MaxLength(100)] public string BlockCode { get; set; } = "";
        [MaxLength(150)] public string? Chapter { get; set; }
        [MaxLength(200)] public string? SubContent { get; set; }
        public int DisplayOrder { get; set; }
        [MaxLength(300)] public string? BlockTitle { get; set; }
        [MaxLength(50)] public string BlockType { get; set; } = "TABLE";
        [MaxLength(150)] public string? SourceFolder { get; set; }
        [MaxLength(200)] public string? SourceSubContent { get; set; }
        [MaxLength(200)] public string? SourceSheetName { get; set; }
        [MaxLength(100)] public string? TemplateCode { get; set; }
        [MaxLength(100)] public string? PageGroupCode { get; set; }
        [MaxLength(100)] public string? ParentBlockCode { get; set; }
        public bool IsActive { get; set; } = true;
    }

    [Table("pdf_table_columns")]
    public class PdfTableColumn
    {
        public int Id { get; set; }
        [MaxLength(100)] public string BlockCode { get; set; } = "";
        public int DisplayOrder { get; set; }
        [MaxLength(150)] public string ColumnKey { get; set; } = "";
        [MaxLength(250)] public string ColumnTitle { get; set; } = "";
        [MaxLength(500)] public string JsonPath { get; set; } = "";
        public decimal? WidthPercent { get; set; }
        [MaxLength(20)] public string Align { get; set; } = "left";
        [MaxLength(50)] public string FormatType { get; set; } = "text";
        public bool IsVisible { get; set; } = true;
    }

    [Table("pdf_chart_config")]
    public class PdfChartConfig
    {
        public int Id { get; set; }
        [MaxLength(100)] public string BlockCode { get; set; } = "";
        [MaxLength(100)] public string? ParentTableBlockCode { get; set; }
        [MaxLength(300)] public string? ChartTitle { get; set; }
        [MaxLength(50)] public string ChartType { get; set; } = "bar";
        [MaxLength(200)] public string? SourceSheetName { get; set; }
        public string? FixedLabelsJson { get; set; }
        public string? SeriesJson { get; set; }
        public bool ShowLegend { get; set; } = true;
        public bool ShowDataLabels { get; set; } = true;
        public int HeightPx { get; set; } = 280;
    }

    [Table("pdf_page_layout_rules")]
    public class PdfPageLayoutRule
    {
        public int Id { get; set; }
        [MaxLength(100)] public string BlockCode { get; set; } = "";
        public int? MaxRowsPerPage { get; set; }
        public int? MaxRowsFirstPage { get; set; }
        public int? MaxRowsNextPage { get; set; }
        public bool AllowContinuation { get; set; } = true;
        [MaxLength(50)] public string? ContinueText { get; set; } = "Contd...";
        public bool RepeatHeader { get; set; } = true;
        public bool KeepTableAndChartTogether { get; set; }
        [MaxLength(50)] public string SplitMode { get; set; } = "row";
        [MaxLength(100)] public string? AnnexureCode { get; set; }
        public int? FontSizePx { get; set; }
        [MaxLength(100)] public string? TableCssClass { get; set; }
    }

    [Table("pdf_theme_config")]
    public class PdfThemeConfig
    {
        public int Id { get; set; }
        public int? StateId { get; set; }
        public int? DistrictId { get; set; }
        [MaxLength(20)] public string PrimaryColor { get; set; } = "#0098CA";
        [MaxLength(20)] public string SecondaryColor { get; set; } = "#2C2B2A";
        [MaxLength(20)] public string HeadingColor { get; set; } = "#111111";
        [MaxLength(20)] public string HeaderBackgroundColor { get; set; } = "#eeeeee";
        [MaxLength(20)] public string HeaderTextColor { get; set; } = "#111111";
        [MaxLength(20)] public string PageBackgroundColor { get; set; } = "#ffffff";
        [MaxLength(20)] public string CoverBackgroundColor { get; set; } = "#f2f2f2";
        [MaxLength(20)] public string TableHeaderBackgroundColor { get; set; } = "#67d9ff";
        [MaxLength(20)] public string TableRowAlternateColor { get; set; } = "#f4f7f9";
        [MaxLength(20)] public string TableBorderColor { get; set; } = "#d9e2e7";
        [MaxLength(20)] public string FooterShapeColor { get; set; } = "#0098CA";
        [MaxLength(20)] public string FooterTextColor { get; set; } = "#ffffff";
        [MaxLength(20)] public string PageNumberColor { get; set; } = "#ffffff";
        [MaxLength(100)] public string FontFamily { get; set; } = "Arial, sans-serif";
        public bool IsActive { get; set; } = true;
    }

    [Table("book_generation_jobs")]
    public class BookGenerationJob
    {
        public int Id { get; set; }
        public int StateId { get; set; }
        public int DistrictId { get; set; }
        public int? FactbookId { get; set; }
        [MaxLength(30)] public string Status { get; set; } = "Pending";
        [MaxLength(500)] public string? OutputFilePath { get; set; }
        [MaxLength(150)] public string? CurrentStep { get; set; }
        public int ProgressPercent { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? StartedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public string? ErrorMessage { get; set; }
    }

    [Table("book_generation_logs")]
    public class BookGenerationLog
    {
        public int Id { get; set; }
        public int JobId { get; set; }
        [MaxLength(30)] public string Level { get; set; } = "Info";
        [MaxLength(150)] public string? Chapter { get; set; }
        [MaxLength(100)] public string? BlockCode { get; set; }
        [MaxLength(500)] public string Message { get; set; } = "";
        public string? ExceptionDetail { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}
