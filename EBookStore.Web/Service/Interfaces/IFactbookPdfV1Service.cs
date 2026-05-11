using EBookStore.Web.Models;

namespace EBookStore.Web.Service.Interfaces
{
    public interface IFactbookPdfV1JobService
    {
        Task<BookGenerationJob> StartAsync(int factbookId);
        Task<FactbookPdfV1JobStatusDto?> GetStatusAsync(int jobId);
    }

    public class FactbookPdfV1JobStatusDto
    {
        public int JobId { get; set; }
        public string Status { get; set; } = "";
        public string? CurrentStep { get; set; }
        public int ProgressPercent { get; set; }
        public string? OutputFilePath { get; set; }
        public string? ErrorMessage { get; set; }
        public int WarningCount { get; set; }
        public DateTime? CompletedAt { get; set; }
    }
}
