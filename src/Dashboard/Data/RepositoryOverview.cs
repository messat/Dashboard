using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Dashboard.Data
{
    // The read Repositories and Home share, moved out of RepositoryListQueries rather than copied (Issue 6 design, decision 3):
    // every repository, its newest scan run, and its open findings, counted once by repository, severity and type. The
    // repositories' severity counts and the type totals add up the same rows, so Home's bars, cards and donut always agree.
    internal static class RepositoryOverview
    {
        // Three small queries joined here rather than one large one: a handful of repositories, read every 10 seconds
        // (Issue 3 design, decision 2), each query plain enough for SQL Server and SQLite alike
        public static async Task<HomeOverview> ReadAsync(DashboardDbContext context, DateTime nowUtc, CancellationToken cancellationToken)
        {
            List<Repository> repositories = await context.Repositories.AsNoTracking().ToListAsync(cancellationToken);

            // Each repository's newest run, the highest Id on a tie, whatever its trigger (Issue 3 design, decision 8).
            // RepoScanner indexes (RepositoryId, StartedUtc) for this.
            List<ScanRun> latestRuns = await context.ScanRuns.AsNoTracking()
                .GroupBy(run => run.RepositoryId)
                .Select(runs => runs.OrderByDescending(run => run.StartedUtc).ThenByDescending(run => run.Id).First())
                .ToListAsync(cancellationToken);

            // Open as the Findings page lists it, so a repository's "2 Critical" matches the page its row opens: Resolved
            // and current false positives are not counted, and an expired false positive is, because the database says
            // Suppressed until the next scan reopens it (Issue 3 design, decision 7 as amended; Issue 5 design, decisions
            // 9 and 10; RepoScanner ADR-019). Grouped by type too, for Home's donut (Issue 6 design, decision 3).
            List<OpenCount> openCounts = await context.Findings.AsNoTracking()
                .Where(FindingStates.Is(FindingState.Open, nowUtc))
                .GroupBy(finding => new { finding.RepositoryId, finding.Severity, finding.ScannerType })
                .Select(findings => new OpenCount(findings.Key.RepositoryId, findings.Key.Severity, findings.Key.ScannerType, findings.Count()))
                .ToListAsync(cancellationToken);

            Dictionary<int, ScanRun> latestByRepository = latestRuns.ToDictionary(run => run.RepositoryId);
            Dictionary<(int RepositoryId, Severity Severity), int> openByRepository = openCounts
                .GroupBy(count => (count.RepositoryId, count.Severity))
                .ToDictionary(counts => counts.Key, counts => counts.Sum(count => count.Count));

            List<RepositorySummary> summaries = repositories
                .Select(repository => Summarise(repository, latestByRepository, openByRepository))
                // Rows never swap places between re-reads (Issue 3 design, decision 13)
                .OrderBy(summary => summary.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(summary => summary.ProjectName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(summary => summary.AzureDevOpsId)
                .ToList();

            return new HomeOverview(
                summaries,
                OpenOfType(openCounts, ScannerType.Secret),
                OpenOfType(openCounts, ScannerType.Package),
                OpenOfType(openCounts, ScannerType.CodePattern));
        }

        private static int OpenOfType(IEnumerable<OpenCount> openCounts, ScannerType type)
        {
            return openCounts.Where(count => count.Type == type).Sum(count => count.Count);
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

        // One repository's open findings of one severity and one type
        private sealed record OpenCount(int RepositoryId, Severity Severity, ScannerType Type, int Count);
    }
}
