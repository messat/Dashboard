using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Queue;

namespace Dashboard.Tests.Components
{
    // Stands in for the Scan now button's sender. Records each repository ID it is asked for, and answers Outcome (Sent
    // unless a test sets NotSent), or, for a repository with a hold, waits until the test completes it. A held request
    // ends as ScanNow does when the caller's token is cancelled: by throwing, and only then (Issue 3 design, decision 20).
    internal sealed class FakeScanNow : IScanNow
    {
        public List<int> Requests { get; } = new List<int>();

        public ScanNowOutcome Outcome { get; set; } = ScanNowOutcome.Sent;

        // Requests for these repositories wait until the test completes their source
        public Dictionary<int, TaskCompletionSource<ScanNowOutcome>> Holds { get; } = new Dictionary<int, TaskCompletionSource<ScanNowOutcome>>();

        // Holds the next requests for a repository, and returns the source that lets them go
        public TaskCompletionSource<ScanNowOutcome> Hold(int repositoryId)
        {
            TaskCompletionSource<ScanNowOutcome> hold = new TaskCompletionSource<ScanNowOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
            Holds[repositoryId] = hold;
            return hold;
        }

        public Task<ScanNowOutcome> RequestAsync(int repositoryId, CancellationToken cancellationToken)
        {
            Requests.Add(repositoryId);
            if (Holds.TryGetValue(repositoryId, out TaskCompletionSource<ScanNowOutcome>? hold))
            {
                return hold.Task.WaitAsync(cancellationToken);
            }

            return Task.FromResult(Outcome);
        }
    }
}
