using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Data;

namespace Dashboard.Tests.Data
{
    // One call a page or the dialog made: which action, on which finding, and what it was given. The reason and the date are
    // Mark false positive's; the state is Reopen's, the state the page showed (Issue 5 design, decisions 40 and 43).
    internal sealed record TriageCall(string Method, int FindingId, string? Reason, DateTime? SuppressedUntilUtc, FindingState? State);

    // Stands in for the triage writes, as FakeFindingQueries stands in for the reads. Records each call, and answers Outcome
    // (Saved unless a test sets another), or, once a test holds the calls, waits until the test completes the hold, so a test
    // can click again while a save is still running. A held call ends as FindingTriage does when the caller's token is
    // cancelled: by throwing, and only then (decision 46).
    internal sealed class FakeFindingTriage : IFindingTriage
    {
        private TaskCompletionSource<TriageOutcome>? _hold;

        public List<TriageCall> Calls { get; } = new List<TriageCall>();

        public TriageOutcome Outcome { get; set; } = TriageOutcome.Saved;

        // The token the last call was given, so a test can see the dialog cancel a save it closed during
        public CancellationToken LastToken { get; private set; }

        // Holds the next calls, and returns the source that lets them go
        public TaskCompletionSource<TriageOutcome> Hold()
        {
            _hold = new TaskCompletionSource<TriageOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
            return _hold;
        }

        public Task<TriageOutcome> MarkFalsePositiveAsync(int findingId, string reason, DateTime? suppressedUntilUtc, CancellationToken cancellationToken)
        {
            return Answer(new TriageCall(nameof(MarkFalsePositiveAsync), findingId, reason, suppressedUntilUtc, null), cancellationToken);
        }

        public Task<TriageOutcome> MarkResolvedAsync(int findingId, CancellationToken cancellationToken)
        {
            return Answer(new TriageCall(nameof(MarkResolvedAsync), findingId, null, null, null), cancellationToken);
        }

        public Task<TriageOutcome> ReopenAsync(int findingId, FindingState shownState, CancellationToken cancellationToken)
        {
            return Answer(new TriageCall(nameof(ReopenAsync), findingId, null, null, shownState), cancellationToken);
        }

        private Task<TriageOutcome> Answer(TriageCall call, CancellationToken cancellationToken)
        {
            Calls.Add(call);
            LastToken = cancellationToken;
            return _hold is null ? Task.FromResult(Outcome) : _hold.Task.WaitAsync(cancellationToken);
        }
    }
}
