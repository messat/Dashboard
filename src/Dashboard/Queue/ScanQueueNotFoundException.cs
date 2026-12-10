using System;

namespace Dashboard.Queue
{
    // The queue does not exist: fixed by creating it or correcting Dashboard:Queue:Name, so ScanNow logs it on a line
    // of its own (Issue 3 design, decision 21). The dashboard never creates queues: in Azure its identity may only add
    // messages (decision 19; RepoScanner ADR-014). The enqueuer's, with the dashboard's setting in the message.
    public sealed class ScanQueueNotFoundException : Exception
    {
        public ScanQueueNotFoundException(string queueName, Exception innerException)
            : base("The queue " + queueName + " does not exist. Create it, or correct Dashboard:Queue:Name.", innerException)
        {
        }
    }
}
