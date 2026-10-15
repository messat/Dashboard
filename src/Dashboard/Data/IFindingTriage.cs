using System;
using System.Threading;
using System.Threading.Tasks;

namespace Dashboard.Data
{
    // The dashboard's writes to the scan database: each one conditional update of a finding and its event, in one transaction,
    // with the name of whoever made it. An interface, so the pages' and the dialog's bUnit tests give it a fake (Issue 5 design,
    // decisions 4, 40, 42, 43 and 46; DASH-ADR-004).
    public interface IFindingTriage
    {
        // Marks the finding false positive while it is still Open by decision 9's rule, with the reason, trimmed, and the day it
        // ends at 00:00 UTC, or null for no end. A reason that is blank after trimming, or over 1000 characters after trimming,
        // or an end at or before now, which would save a false positive already expired, throws ArgumentException before
        // anything is read or saved. Otherwise Saved, Changed or Failed, with each logged once; throws only when
        // cancellationToken is cancelled.
        Task<TriageOutcome> MarkFalsePositiveAsync(int findingId, string reason, DateTime? suppressedUntilUtc, CancellationToken cancellationToken);

        // Marks the finding resolved while it is still Open by decision 9's rule: Status Resolved and ResolvedUtc now, with a
        // Resolved event, and the suppression columns left as they are (decision 42). Otherwise as MarkFalsePositiveAsync.
        Task<TriageOutcome> MarkResolvedAsync(int findingId, CancellationToken cancellationToken);

        // Reopens the finding while it is still in shownState, the Suppressed or Resolved state the page showed: Status Open and
        // ResolvedUtc empty, with a Reopened event and no detail, and the suppression columns kept for reference (decision 43).
        // shownState Open, which has nothing to reopen, throws ArgumentException before anything is read or saved. Otherwise
        // as MarkFalsePositiveAsync.
        Task<TriageOutcome> ReopenAsync(int findingId, FindingState shownState, CancellationToken cancellationToken);
    }
}
