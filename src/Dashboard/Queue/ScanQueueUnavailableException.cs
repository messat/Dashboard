using System;

namespace Dashboard.Queue
{
    // A send still failed after the SDK's retries: the queue could not be reached, or refused the identity. ScanNow
    // logs it and the click fails; the page stays up (Issue 3 design, decision 21). The enqueuer's, unchanged.
    public sealed class ScanQueueUnavailableException : Exception
    {
        public ScanQueueUnavailableException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
