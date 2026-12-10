using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Dashboard.Data
{
    // The dashboard's writes to the scan database. Each is one conditional UPDATE of the finding and the INSERT of its event,
    // in one transaction, with the name ITriageActor gives: the UPDATE applies only while the finding is still in the state the
    // page showed, so a page up to 10 seconds old never overwrites what a scan has just changed (Issue 5 design, decisions 4,
    // 40, 42 and 43; DASH-ADR-004). As FindingQueries: a singleton, a short-lived context per call, the clock injected. Every
    // outcome is logged once and returned, never thrown, and only the caller's own cancellation goes through, as ScanNow does
    // (decision 46).
    public sealed class FindingTriage : IFindingTriage
    {
        // The columns' length, SuppressionReason's and FindingEvents.Detail's, as RepoScanner maps them (decision 5). SQLite
        // does not enforce lengths, so this check is what stands between a longer reason and SQL Server (Issue 5 plan, Review
        // Focus 3).
        internal const int ReasonMaxLength = 1000;

        private readonly IDbContextFactory<DashboardDbContext> _contextFactory;
        private readonly TimeProvider _clock;
        private readonly ITriageActor _actor;
        private readonly ILogger<FindingTriage> _logger;

        public FindingTriage(IDbContextFactory<DashboardDbContext> contextFactory, TimeProvider clock, ITriageActor actor, ILogger<FindingTriage> logger)
        {
            _contextFactory = contextFactory;
            _clock = clock;
            _actor = actor;
            _logger = logger;
        }

        public async Task<TriageOutcome> MarkFalsePositiveAsync(int findingId, string reason, DateTime? suppressedUntilUtc, CancellationToken cancellationToken)
        {
            // Refused before anything is read: the check constraint lets an empty string through, and the dialog's own checks
            // can be got round (decisions 7 and 40)
            string trimmed = TrimmedReason(reason);

            // One reading of the clock, so the state the update checks and the event's time are the same instant, and one of the
            // name, so the finding and its event agree on it (decisions 2 and 9)
            DateTime nowUtc = _clock.GetUtcNow().UtcDateTime;
            string actor = _actor.Name;

            // A date at or before now would save a false positive already expired, Open by decision 9's rule, while the page
            // says it was marked. Refused before anything is read, as a blank reason is: a dialog left open across midnight
            // UTC could send one (decisions 9, 39 and 40).
            if (suppressedUntilUtc is DateTime until && until <= nowUtc)
            {
                throw new ArgumentException($"A false positive cannot be suppressed until {until:O}, which is not after now, {nowUtc:O}.", nameof(suppressedUntilUtc));
            }

            // Only while it is still Open by decision 9's rule, the rule the pages show it by: Open, or a false positive whose
            // date has passed (decision 40)
            TriageOutcome outcome = await SaveAsync(
                findingId,
                FindingState.Open,
                nowUtc,
                actor,
                (matching, token) => matching.ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(finding => finding.Status, FindingStatus.Suppressed)
                        .SetProperty(finding => finding.SuppressionReason, trimmed)
                        .SetProperty(finding => finding.SuppressedUntilUtc, suppressedUntilUtc)
                        .SetProperty(finding => finding.SuppressedBy, actor),
                    token),
                FindingEventType.Suppressed,
                trimmed,
                cancellationToken);

            // Logged only once committed, so each line is a change in the database (decision 46)
            if (outcome == TriageOutcome.Saved)
            {
                _logger.LogInformation("Finding {FindingId} marked false positive by {Actor}", findingId, actor);
            }

            return outcome;
        }

        public async Task<TriageOutcome> MarkResolvedAsync(int findingId, CancellationToken cancellationToken)
        {
            DateTime nowUtc = _clock.GetUtcNow().UtcDateTime;
            string actor = _actor.Name;

            // Only while it is still Open, as Mark false positive: the status and the time it was resolved change, and the
            // suppression columns stay as they are, an expired false positive's among them (decision 42)
            TriageOutcome outcome = await SaveAsync(
                findingId,
                FindingState.Open,
                nowUtc,
                actor,
                (matching, token) => matching.ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(finding => finding.Status, FindingStatus.Resolved)
                        .SetProperty(finding => finding.ResolvedUtc, nowUtc),
                    token),
                FindingEventType.Resolved,
                null,
                cancellationToken);

            if (outcome == TriageOutcome.Saved)
            {
                _logger.LogInformation("Finding {FindingId} marked resolved by {Actor}", findingId, actor);
            }

            return outcome;
        }

        public async Task<TriageOutcome> ReopenAsync(int findingId, FindingState shownState, CancellationToken cancellationToken)
        {
            // An Open finding has nothing to reopen, and the page never offers it; refused before anything is read, whoever
            // asks (decision 43)
            if (shownState != FindingState.Suppressed && shownState != FindingState.Resolved)
            {
                throw new ArgumentException($"A finding shown as {shownState} cannot be reopened; only Suppressed and Resolved findings can.", nameof(shownState));
            }

            DateTime nowUtc = _clock.GetUtcNow().UtcDateTime;
            string actor = _actor.Name;

            // Only while it is still in the state the page showed. Open again, with no resolved time; the false positive's
            // reason, date and name are kept for reference, as the scanner keeps them when a false positive expires
            // (decision 43; RepoScanner's reconciliation rule 6). The Reopened event is an event of its own, so the first
            // one is not erased and the history stays a full record (decision 47; RepoScanner ADR-019).
            TriageOutcome outcome = await SaveAsync(
                findingId,
                shownState,
                nowUtc,
                actor,
                (matching, token) => matching.ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(finding => finding.Status, FindingStatus.Open)
                        .SetProperty(finding => finding.ResolvedUtc, (DateTime?)null),
                    token),
                FindingEventType.Reopened,
                null,
                cancellationToken);

            if (outcome == TriageOutcome.Saved)
            {
                _logger.LogInformation("Finding {FindingId} reopened by {Actor}", findingId, actor);
            }

            return outcome;
        }

        // What the three actions share, which is all but the change itself: the transaction, the update that applies only while
        // the finding is in the state the page showed, the event that makes the change part of its history, and the outcomes.
        // The caller gives the update, to run on the one finding in that state, and the event's type and detail, and logs the
        // line for a saved change, which this does not, so each line keeps its own words.
        private async Task<TriageOutcome> SaveAsync(
            int findingId,
            FindingState shownState,
            DateTime nowUtc,
            string actor,
            Func<IQueryable<Finding>, CancellationToken, Task<int>> update,
            FindingEventType eventType,
            string? eventDetail,
            CancellationToken cancellationToken)
        {
            try
            {
                using (DashboardDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken))
                {
                    // Rolled back when disposed without a commit, so a save that fails or is cancelled part way leaves nothing
                    // behind (decision 46)
                    await using (IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(cancellationToken))
                    {
                        // Only while it is still in the state the page showed, by decision 9's rule, the rule the pages show it
                        // by. The rule is in the WHERE, so the check and the change are one statement, with no moment between
                        // them for a scan to change the finding (decision 4).
                        int updated = await update(
                            context.Findings
                                .Where(finding => finding.Id == findingId)
                                .Where(FindingStates.Is(shownState, nowUtc)),
                            cancellationToken);

                        if (updated == 0)
                        {
                            // In another state, or not there: the page showed a state the finding is no longer in, so nothing is
                            // saved and the page shows its latest state (decision 41)
                            await transaction.RollbackAsync(cancellationToken);
                            _logger.LogInformation("Finding {FindingId} changed before the change by {Actor} was saved; nothing was saved", findingId, actor);
                            return TriageOutcome.Changed;
                        }

                        // The event that makes the change part of the finding's history, with who and, for a false positive, why.
                        // No scan caused it, so it has no scan run (decisions 40, 42 and 43; RepoScanner ADR-019).
                        context.FindingEvents.Add(new FindingEvent
                        {
                            FindingId = findingId,
                            EventType = eventType,
                            OccurredUtc = nowUtc,
                            Actor = actor,
                            Detail = eventDetail
                        });
                        await context.SaveChangesAsync(cancellationToken);
                        await transaction.CommitAsync(cancellationToken);
                    }
                }
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Any failure the caller did not cause: one line with the exception, and the page shows its bar (decision 46)
                _logger.LogError(exception, "Could not save a change to finding {FindingId}", findingId);
                return TriageOutcome.Failed;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The caller went away mid-save. Microsoft.Data.SqlClient can report a cancelled command as a SqlException,
                // so whatever the save threw goes through as the caller's own cancellation, unlogged: it is not a failed save
                // (decision 46; Issue 3 plan, Review Focus 5)
                throw new OperationCanceledException("The save was cancelled by the caller.", exception, cancellationToken);
            }

            return TriageOutcome.Saved;
        }

        // The reason as it is saved: trimmed, and neither blank nor longer than its column (decision 40)
        private static string TrimmedReason(string reason)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(reason);

            string trimmed = reason.Trim();
            if (trimmed.Length > ReasonMaxLength)
            {
                throw new ArgumentException($"The reason is {trimmed.Length} characters after trimming; at most {ReasonMaxLength} can be saved.", nameof(reason));
            }

            return trimmed;
        }
    }
}
