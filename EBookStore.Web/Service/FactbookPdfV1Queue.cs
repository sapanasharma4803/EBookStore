using System.Threading.Channels;

namespace EBookStore.Web.Service
{
    public class FactbookPdfV1Queue
    {
        private readonly Channel<int> _queue = Channel.CreateUnbounded<int>();

        public ValueTask QueueAsync(int jobId)
        {
            return _queue.Writer.WriteAsync(jobId);
        }

        public IAsyncEnumerable<int> ReadAllAsync(CancellationToken cancellationToken)
        {
            return _queue.Reader.ReadAllAsync(cancellationToken);
        }
    }
}
