using System;
using System.Linq.Expressions;

namespace Dashboard.Data
{
    // The three states a finding is shown in. They are the dashboard's, not RepoScanner's: a false positive whose date has
    // passed is still Suppressed in the database until the next scan reopens it, and the dashboard already shows it as
    // Open (Issue 5 design, decision 9).
    public enum FindingState
    {
        // Status is Open, or Suppressed with a date at or before now: an expired false positive
        Open,

        // Suppressed with no date, or a date after now
        Suppressed,

        // Status is Resolved, whether the scanner or a developer resolved it
        Resolved
    }

    // One rule for the state, in memory and in SQL, so the Findings page, a finding's own page and Repositories' open
    // counts can never disagree about what is open (Issue 5 design, decisions 9 and 10)
    public static class FindingStates
    {
        // The state of one finding at nowUtc. An until date at or before now has passed, as in RepoScanner's
        // reconciliation rule 6, so it is Open (RepoScanner ADR-019). The dates the database gives back have no Kind, so
        // they are compared as they are and read as UTC, as everywhere in the dashboard.
        public static FindingState Of(FindingStatus status, DateTime? suppressedUntilUtc, DateTime nowUtc)
        {
            switch (status)
            {
                case FindingStatus.Open:
                    return FindingState.Open;
                case FindingStatus.Resolved:
                    return FindingState.Resolved;
                case FindingStatus.Suppressed:
                    // No date means suppressed for good (ADR-019)
                    return suppressedUntilUtc is DateTime until && until <= nowUtc ? FindingState.Open : FindingState.Suppressed;
                default:
                    throw new ArgumentOutOfRangeException(nameof(status), status, "The finding's status is not one the dashboard knows.");
            }
        }

        // The same rule as Of, as a condition EF Core turns into SQL. The date is a parameter of the query, so the clock
        // is the caller's and not the database's. A stale until date on a row that is not Suppressed changes nothing.
        public static Expression<Func<Finding, bool>> Is(FindingState state, DateTime nowUtc)
        {
            switch (state)
            {
                case FindingState.Open:
                    return finding => finding.Status == FindingStatus.Open
                        || (finding.Status == FindingStatus.Suppressed && finding.SuppressedUntilUtc != null && finding.SuppressedUntilUtc <= nowUtc);
                case FindingState.Suppressed:
                    return finding => finding.Status == FindingStatus.Suppressed
                        && (finding.SuppressedUntilUtc == null || finding.SuppressedUntilUtc > nowUtc);
                case FindingState.Resolved:
                    return finding => finding.Status == FindingStatus.Resolved;
                default:
                    throw new ArgumentOutOfRangeException(nameof(state), state, "The finding state is not one the dashboard knows.");
            }
        }
    }
}
