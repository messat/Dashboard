using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Dashboard.Data
{
    // Reads the Findings page's rows. As ScanRunQueries: each call makes its own short-lived context, since a circuit can
    // last for hours and a DbContext is not safe for concurrent use, and reads without tracking (Issue 5 design,
    // decision 11; Issue 4 design, decision 9). The clock is injected, since a false positive's state depends on it
    // (decision 9).
    public sealed class FindingQueries : IFindingQueries
    {
        // LIKE has no escape character unless each call names one. A backslash is the usual choice, and SQL Server and
        // SQLite both take it.
        private const string LikeEscape = "\\";

        // Critical 3, High 2, Medium 1, Low 0, as a conditional EF Core turns into a CASE. Severity is stored as text, so
        // ordering by the column would put Critical, High, Low, Medium (decision 12).
        private static readonly Expression<Func<Finding, int>> SeverityRank = finding =>
            finding.Severity == Severity.Critical ? 3
            : finding.Severity == Severity.High ? 2
            : finding.Severity == Severity.Medium ? 1
            : 0;

        private readonly IDbContextFactory<DashboardDbContext> _contextFactory;
        private readonly TimeProvider _clock;

        public FindingQueries(IDbContextFactory<DashboardDbContext> contextFactory, TimeProvider clock)
        {
            _contextFactory = contextFactory;
            _clock = clock;
        }

        // Filtering, ordering and paging all run in SQL, since the table only grows and the page re-reads every 10 seconds
        // (decision 11). The model has no navigation from a finding to its repository (DASH-ADR-001), so the repository is
        // joined in with a LINQ join, on the one page of findings only.
        public async Task<FindingPage> ListAsync(FindingFilter filter, int skip, int take, CancellationToken cancellationToken)
        {
            // Checked before a context is made: a skip below 0 or a take below 1 is a bug in the caller, not an empty page
            if (skip < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(skip), skip, "The number of findings to skip cannot be negative.");
            }

            if (take < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(take), take, "At least one finding must be taken.");
            }

            // One reading of the clock for the whole call, so the filter and every row's state judge the same instant
            DateTime nowUtc = _clock.GetUtcNow().UtcDateTime;

            using (DashboardDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken))
            {
                IQueryable<Finding> matching = Filter(context.Findings.AsNoTracking(), filter, nowUtc);

                // Two counts rather than the page's length: MatchingCount for the paginator and "25 findings, filtered from
                // 41", TotalCount for the "from 41", which counts Suppressed and Resolved too (decision 11). Neither joins
                // the repository, as every finding has one (RepoScanner's foreign key).
                int matchingCount = await matching.CountAsync(cancellationToken);
                int totalCount = await context.Findings.CountAsync(cancellationToken);

                // Worst first, then seen most recently, then the highest Id, so rows never swap places between re-reads
                // (decision 12)
                List<StoredFinding> stored = await matching
                    .OrderByDescending(SeverityRank)
                    .ThenByDescending(finding => finding.LastSeenUtc)
                    .ThenByDescending(finding => finding.Id)
                    .Skip(skip)
                    .Take(take)
                    .Join(
                        context.Repositories.AsNoTracking(),
                        finding => finding.RepositoryId,
                        repository => repository.Id,
                        (finding, repository) => new StoredFinding(
                            finding.Id,
                            repository.Id,
                            repository.AzureDevOpsId,
                            repository.ProjectName,
                            repository.Name,
                            finding.Severity,
                            finding.ScannerType,
                            finding.RuleId,
                            finding.FilePath,
                            finding.LineNumber,
                            finding.PackageName,
                            finding.PackageVersion,
                            finding.AdvisoryUrl,
                            finding.FirstSeenUtc,
                            finding.LastSeenUtc,
                            finding.Status,
                            finding.SuppressedUntilUtc))
                    .ToListAsync(cancellationToken);

                // The state is worked out here, by the same rule the filter used in SQL (decision 9)
                List<FindingRow> rows = stored
                    .Select(finding => new FindingRow(
                        finding.Id,
                        finding.RepositoryId,
                        finding.AzureDevOpsId,
                        finding.ProjectName,
                        finding.RepositoryName,
                        finding.Severity,
                        finding.ScannerType,
                        finding.RuleId,
                        finding.FilePath,
                        finding.LineNumber,
                        finding.PackageName,
                        finding.PackageVersion,
                        finding.AdvisoryUrl,
                        finding.FirstSeenUtc,
                        finding.LastSeenUtc,
                        FindingStates.Of(finding.Status, finding.SuppressedUntilUtc, nowUtc),
                        finding.SuppressedUntilUtc))
                    .ToList();

                return new FindingPage(rows, matchingCount, totalCount);
            }
        }

        // The same list Scan activity's select reads, from the one piece of code (decision 11)
        public async Task<IReadOnlyList<RepositoryOption>> ListRepositoriesAsync(CancellationToken cancellationToken)
        {
            using (DashboardDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken))
            {
                return await RepositoryOptions.ListAsync(context, cancellationToken);
            }
        }

        // One finding for its own page: every column, the repository it belongs to, whether another repository has the same
        // name and project, and its events (decision 11). Null for an Id no finding has: a finding is never deleted, so that
        // is a wrong link (decision 38).
        public async Task<FindingDetail?> GetAsync(int id, CancellationToken cancellationToken)
        {
            // One reading of the clock, so the state is judged at the instant of the read, as a grid row's is
            DateTime nowUtc = _clock.GetUtcNow().UtcDateTime;

            using (DashboardDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken))
            {
                // The finding and its repository by the same LINQ join the grid uses, since the model has no navigation
                // between them (DASH-ADR-001). Every mapped column comes with the finding, and Fingerprint and SecretHash
                // are not mapped (decision 5).
                StoredDetail? stored = await context.Findings.AsNoTracking()
                    .Where(finding => finding.Id == id)
                    .Join(
                        context.Repositories.AsNoTracking(),
                        finding => finding.RepositoryId,
                        repository => repository.Id,
                        (finding, repository) => new StoredDetail(finding, repository))
                    .SingleOrDefaultAsync(cancellationToken);

                if (stored is null)
                {
                    return null;
                }

                Finding found = stored.Finding;
                Repository owner = stored.Repository;

                // A twin is another repository with the same name and project, ignoring case, as RepositoryLabel.Twins
                // works it out for the grid. Both sides are upper-cased, so SQLite, which compares text exactly, and SQL
                // Server, whose default collation ignores case, agree.
                string name = owner.Name.ToUpperInvariant();
                string project = owner.ProjectName.ToUpperInvariant();
                bool isTwin = await context.Repositories.AsNoTracking()
                    .AnyAsync(
                        other => other.Id != owner.Id && other.Name.ToUpper() == name && other.ProjectName.ToUpper() == project,
                        cancellationToken);

                // Newest first, and the highest Id of two at the same moment, so the history never swaps rows between
                // re-reads (decision 11). The scan that caused an event is not shown, so it is not read.
                List<FindingEventRow> events = await context.FindingEvents.AsNoTracking()
                    .Where(findingEvent => findingEvent.FindingId == id)
                    .OrderByDescending(findingEvent => findingEvent.OccurredUtc)
                    .ThenByDescending(findingEvent => findingEvent.Id)
                    .Select(findingEvent => new FindingEventRow(findingEvent.Id, findingEvent.EventType, findingEvent.OccurredUtc, findingEvent.Actor, findingEvent.Detail))
                    .ToListAsync(cancellationToken);

                return new FindingDetail(
                    found.Id,
                    found.Severity,
                    found.ScannerType,
                    found.RuleId,
                    found.FilePath,
                    found.LineNumber,
                    found.Message,
                    found.MaskedPreview,
                    found.PackageName,
                    found.PackageVersion,
                    found.AdvisoryUrl,
                    found.Status,
                    FindingStates.Of(found.Status, found.SuppressedUntilUtc, nowUtc),
                    found.FirstSeenUtc,
                    found.LastSeenUtc,
                    found.ResolvedUtc,
                    found.SuppressedUntilUtc,
                    found.SuppressedBy,
                    found.SuppressionReason,
                    owner.Id,
                    owner.AzureDevOpsId,
                    owner.ProjectName,
                    owner.Name,
                    owner.DefaultBranch,
                    isTwin,
                    events);
            }
        }

        // The findings the filter lets through: the one repository if one is chosen, any of the severities and any of the
        // types if any are chosen, the state, and the search (decisions 11 and 26). Severity and type are stored as text,
        // and EF Core applies that conversion to each value in the list.
        private static IQueryable<Finding> Filter(IQueryable<Finding> findings, FindingFilter filter, DateTime nowUtc)
        {
            IQueryable<Finding> filtered = findings;

            if (filter.RepositoryId is int repositoryId)
            {
                filtered = filtered.Where(finding => finding.RepositoryId == repositoryId);
            }

            // None chosen means all, so no condition at all
            if (filter.Severities.Count > 0)
            {
                filtered = filtered.Where(finding => filter.Severities.Contains(finding.Severity));
            }

            if (filter.Types.Count > 0)
            {
                filtered = filtered.Where(finding => filter.Types.Contains(finding.ScannerType));
            }

            // A null state is All
            if (filter.State is FindingState state)
            {
                filtered = filtered.Where(FindingStates.Is(state, nowUtc));
            }

            // The text is trimmed and an empty one is no search (decision 26)
            string? search = filter.Search?.Trim();
            if (!string.IsNullOrEmpty(search))
            {
                // Passed as a parameter, never joined into the SQL, with LIKE's own characters escaped so they match as
                // themselves: % and _ are its wildcards, [ opens a character class in SQL Server, and the escape
                // character itself must be escaped first. SQLite's LIKE ignores case for ASCII, and SQL Server's depends
                // on the column's collation, which is case-insensitive by default.
                string pattern = "%" + EscapeLike(search) + "%";

                // The rule titles live in code, so a title match is a match on the rule's id (decision 26)
                IReadOnlyList<string> ruleIds = FindingRules.IdsWhoseTitleContains(search);

                filtered = filtered.Where(finding =>
                    EF.Functions.Like(finding.FilePath, pattern, LikeEscape)
                    || EF.Functions.Like(finding.Message, pattern, LikeEscape)
                    || EF.Functions.Like(finding.PackageName, pattern, LikeEscape)
                    || EF.Functions.Like(finding.AdvisoryUrl, pattern, LikeEscape)
                    || ruleIds.Contains(finding.RuleId));
            }

            return filtered;
        }

        // The text with each of LIKE's special characters put after the escape character, the escape character first so
        // the ones added for the others are not escaped again
        private static string EscapeLike(string text)
        {
            return text
                .Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
                .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
                .Replace("_", LikeEscape + "_", StringComparison.Ordinal)
                .Replace("[", LikeEscape + "[", StringComparison.Ordinal);
        }

        // A finding and its repository as the database holds them, before the state is worked out and the twin rule applied
        private sealed record StoredDetail(Finding Finding, Repository Repository);

        // One page row as the database holds it, before its state is worked out: the state needs the clock, and EF Core
        // cannot call FindingStates.Of in SQL
        private sealed record StoredFinding(
            int Id,
            int RepositoryId,
            Guid AzureDevOpsId,
            string ProjectName,
            string RepositoryName,
            Severity Severity,
            ScannerType ScannerType,
            string RuleId,
            string FilePath,
            int? LineNumber,
            string? PackageName,
            string? PackageVersion,
            string? AdvisoryUrl,
            DateTime FirstSeenUtc,
            DateTime LastSeenUtc,
            FindingStatus Status,
            DateTime? SuppressedUntilUtc);
    }
}
