using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Dashboard.Data
{
    // Reads the Repositories page's rows. As RepositoryQueries: each call makes its own short-lived context, since a
    // circuit can last for hours and a DbContext is not safe for concurrent use, and reads without tracking (Issue 1
    // design, decisions 8 and 9; Issue 3 design, decision 23). The clock is injected, since whether a false positive still
    // counts as open depends on it (Issue 5 design, decisions 9 and 10).
    public sealed class RepositoryListQueries : IRepositoryListQueries
    {
        private readonly IDbContextFactory<DashboardDbContext> _contextFactory;
        private readonly TimeProvider _clock;

        public RepositoryListQueries(IDbContextFactory<DashboardDbContext> contextFactory, TimeProvider clock)
        {
            _contextFactory = contextFactory;
            _clock = clock;
        }

        // Three small queries joined here rather than one large one: a handful of repositories, read every 10 seconds
        // (Issue 3 design, decision 2), each query plain enough for SQL Server and SQLite alike
        public async Task<IReadOnlyList<RepositorySummary>> ListAsync(CancellationToken cancellationToken)
        {
            // One reading of the clock for the whole call (Issue 5 design, decision 9)
            DateTime nowUtc = _clock.GetUtcNow().UtcDateTime;

            using (DashboardDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken))
            {
                List<Repository> repositories = await context.Repositories.AsNoTracking().ToListAsync(cancellationToken);

                // Each repository's newest run, the highest Id on a tie, whatever its trigger (decision 8). RepoScanner
                // indexes (RepositoryId, StartedUtc) for this.
                List<ScanRun> latestRuns = await context.ScanRuns.AsNoTracking()
                    .GroupBy(run => run.RepositoryId)
                    .Select(runs => runs.OrderByDescending(run => run.StartedUtc).ThenByDescending(run => run.Id).First())
                    .ToListAsync(cancellationToken);

                // Open as the Findings page lists it, so a repository's "2 Critical" matches the page its row opens: Resolved
                // and current false positives are not counted, and an expired false positive is, because the database says
                // Suppressed until the next scan reopens it (decision 7 as amended; Issue 5 design, decisions 9 and 10;
                // RepoScanner ADR-019)
                List<OpenCount> openCounts = await context.Findings.AsNoTracking()
                    .Where(FindingStates.Is(FindingState.Open, nowUtc))
                    .GroupBy(finding => new { finding.RepositoryId, finding.Severity })
                    .Select(findings => new OpenCount(findings.Key.RepositoryId, findings.Key.Severity, findings.Count()))
                    .ToListAsync(cancellationToken);

                Dictionary<int, ScanRun> latestByRepository = latestRuns.ToDictionary(run => run.RepositoryId);
                Dictionary<(int RepositoryId, Severity Severity), int> openByRepository = openCounts.ToDictionary(count => (count.RepositoryId, count.Severity), count => count.Count);

                return repositories
                    .Select(repository => Summarise(repository, latestByRepository, openByRepository))
                    // Rows never swap places between re-reads (decision 13)
                    .OrderBy(summary => summary.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(summary => summary.ProjectName, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(summary => summary.AzureDevOpsId)
                    .ToList();
            }
        }

        public async Task<Repository?> GetAsync(int id, CancellationToken cancellationToken)
        {
            using (DashboardDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken))
            {
                return await context.Repositories.AsNoTracking().SingleOrDefaultAsync(repository => repository.Id == id, cancellationToken);
            }
        }

        private static RepositorySummary Summarise(
            Repository repository,
            Dictionary<int, ScanRun> latestByRepository,
            Dictionary<(int RepositoryId, Severity Severity), int> openByRepository)
        {
            LatestScan? latestScan = latestByRepository.TryGetValue(repository.Id, out ScanRun? run)
                ? new LatestScan(run.Id, run.Status, run.StartedUtc)
                : null;

            return new RepositorySummary(
                repository.Id,
                repository.AzureDevOpsId,
                repository.ProjectName,
                repository.Name,
                repository.DefaultBranch,
                latestScan,
                openByRepository.GetValueOrDefault((repository.Id, Severity.Critical)),
                openByRepository.GetValueOrDefault((repository.Id, Severity.High)),
                openByRepository.GetValueOrDefault((repository.Id, Severity.Medium)),
                openByRepository.GetValueOrDefault((repository.Id, Severity.Low)));
        }

        // One repository's open findings of one severity
        private sealed record OpenCount(int RepositoryId, Severity Severity, int Count);
    }
}
