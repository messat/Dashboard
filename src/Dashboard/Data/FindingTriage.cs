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
    // page showed, so a page up to 10 seconds old never overwrites what a scan has just changed (Issue 5 design, decisions 4
    // and 40; DASH-ADR-004). As FindingQueries: a singleton, a short-lived context per call, the clock injected. Every outcome
    // is logged once and returned, never thrown, and only the caller's own cancellation goes through, as ScanNow does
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

            try
            {
                using (DashboardDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken))
                {
                    // Rolled back when disposed without a commit, so a save that fails or is cancelled part way leaves nothing
                    // behind (decision 46)
                    await using (IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(cancellationToken))
                    {
                        // Only while it is still Open by decision 9's rule, the rule the pages show it by: Open, or a false
                        // positive whose date has passed. The rule is in the WHERE, so the check and the change are one
                        // statement, with no moment between them for a scan to change the finding (decision 4).
                        int updated = await context.Findings
                            .Where(finding => finding.Id == findingId)
                            .Where(FindingStates.Is(FindingState.Open, nowUtc))
                            .ExecuteUpdateAsync(
                                setters => setters
                                    .SetProperty(finding => finding.Status, FindingStatus.Suppressed)
                                    .SetProperty(finding => finding.SuppressionReason, trimmed)
                                    .SetProperty(finding => finding.SuppressedUntilUtc, suppressedUntilUtc)
                                    .SetProperty(finding => finding.SuppressedBy, actor),
                                cancellationToken);

                        if (updated == 0)
                        {
                            // Suppressed, Resolved or not there: the page showed a state the finding is no longer in, so
                            // nothing is saved and the page shows its latest state (decision 41)
                            await transaction.RollbackAsync(cancellationToken);
                            _logger.LogInformation("Finding {FindingId} changed before the change by {Actor} was saved; nothing was saved", findingId, actor);
                            return TriageOutcome.Changed;
                        }

                        // The event that makes the change part of the finding's history, with who and why. No scan caused it,
                        // so it has no scan run (decision 40; RepoScanner ADR-019).
                        context.FindingEvents.Add(new FindingEvent
                        {
                            FindingId = findingId,
                            EventType = FindingEventType.Suppressed,
                            OccurredUtc = nowUtc,
                            Actor = actor,
                            Detail = trimmed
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

            // Logged only once committed, so each line is a change in the database (decision 46)
            _logger.LogInformation("Finding {FindingId} marked false positive by {Actor}", findingId, actor);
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
