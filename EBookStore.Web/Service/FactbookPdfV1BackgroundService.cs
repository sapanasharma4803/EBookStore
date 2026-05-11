namespace EBookStore.Web.Service
{
    public class FactbookPdfV1BackgroundService : BackgroundService
    {
        private readonly FactbookPdfV1Queue _queue;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<FactbookPdfV1BackgroundService> _logger;

        public FactbookPdfV1BackgroundService(
            FactbookPdfV1Queue queue,
            IServiceScopeFactory scopeFactory,
            ILogger<FactbookPdfV1BackgroundService> logger)
        {
            _queue = queue;
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await foreach (var jobId in _queue.ReadAllAsync(stoppingToken))
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var generator = scope.ServiceProvider.GetRequiredService<FactbookPdfV1Generator>();
                    await generator.GenerateAsync(jobId, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Factbook PDF V1 background job failed for JobId {JobId}", jobId);
                }
            }
        }
    }
}
