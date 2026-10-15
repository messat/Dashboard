using System;
using System.Threading;
using System.Threading.Tasks;

namespace Dashboard.Data
{
    // The dashboard's writes to the scan database: each one conditional update of a finding and its event, in one transaction,
    // with the name of whoever made it. An interface, so the pages' and the dialog's bUnit tests give it a fake (Issue 5 design,
    // decisions 4, 40 and 46; DASH-ADR-004).
    public interface IFindingTriage
    {
        // Marks the finding false positive while it is still Open by decision 9's rule, with the reason, trimmed, and the day it
        // ends at 00:00 UTC, or null for no end. A reason that is blank after trimming, or over 1000 characters after trimming,
        // throws ArgumentException before anything is read or saved. Otherwise Saved, Changed or Failed, with each logged once;
        // throws only when cancellationToken is cancelled.
        Task<TriageOutcome> MarkFalsePositiveAsync(int findingId, string reason, DateTime? suppressedUntilUtc, CancellationToken cancellationToken);
    }
}
