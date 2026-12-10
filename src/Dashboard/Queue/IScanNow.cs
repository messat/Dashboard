using System.Threading;
using System.Threading.Tasks;

namespace Dashboard.Queue
{
    // Sends one scan request for a Repositories row to scan-ondemand. An interface so the page's bUnit tests give the
    // button a fake (Issue 3 design, decision 23).
    public interface IScanNow
    {
        // Sent, or NotSent with the reason logged once. Throws only when cancellationToken is cancelled.
        Task<ScanNowOutcome> RequestAsync(int repositoryId, CancellationToken cancellationToken);
    }
}
