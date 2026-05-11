using EBookStore.Web.Data;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class FactbookPdfV1JobService : IFactbookPdfV1JobService
    {
        private readonly MyDBContext _context;
        private readonly FactbookPdfV1Queue _queue;

        public FactbookPdfV1JobService(MyDBContext context, FactbookPdfV1Queue queue)
        {
            _context = context;
            _queue = queue;
        }

        public async Task<BookGenerationJob> StartAsync(int factbookId)
        {
            var factbook = await _context.CreateFactBooks
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == factbookId);

            if (factbook == null)
                throw new InvalidOperationException("Selected factbook was not found.");

            var job = new BookGenerationJob
            {
                StateId = factbook.StateId,
                DistrictId = factbook.DistrictId,
                FactbookId = factbook.Id,
                Status = "Pending",
                CurrentStep = "Queued",
                ProgressPercent = 0,
                CreatedAt = DateTime.Now
            };

            _context.BookGenerationJobs.Add(job);
            await _context.SaveChangesAsync();

            await _queue.QueueAsync(job.Id);
            return job;
        }

        public async Task<FactbookPdfV1JobStatusDto?> GetStatusAsync(int jobId)
        {
            var job = await _context.BookGenerationJobs
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == jobId);

            if (job == null) return null;

            var warningCount = await _context.BookGenerationLogs
                .AsNoTracking()
                .CountAsync(x => x.JobId == jobId && x.Level == "Warning");

            return new FactbookPdfV1JobStatusDto
            {
                JobId = job.Id,
                Status = job.Status,
                CurrentStep = job.CurrentStep,
                ProgressPercent = job.ProgressPercent,
                OutputFilePath = job.OutputFilePath,
                ErrorMessage = job.ErrorMessage,
                WarningCount = warningCount,
                CompletedAt = job.CompletedAt
            };
        }
    }
}
