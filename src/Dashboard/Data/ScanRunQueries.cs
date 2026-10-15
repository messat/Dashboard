using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Dashboard.Data
{
    // Reads the Scan activity page's rows. As RepositoryListQueries: each call makes its own short-lived context, since a
    // circuit can last for hours and a DbContext is not safe for concurrent use, and reads without tracking (Issue 4
    // design, decision 9; Issue 1 design, decisions 8 and 9).
    public sealed class ScanRunQueries : IScanRunQueries
    {
        private readonly IDbContextFactory<DashboardDbContext> _contextFactory;

        public ScanRunQueries(IDbContextFactory<DashboardDbContext> contextFactory)
        {
            _contextFactory = contextFactory;
        }

        // Filtering, ordering and paging all run in SQL, since the table only grows and the page re-reads every 10 seconds
        // (decision 13). The model has no navigation from a run to its repository (DASH-ADR-001), so the repository is
        // joined in with a LINQ join, on the one page of runs only.
        public async Task<ScanRunPage> ListAsync(ScanRunFilter filter, int skip, int take, CancellationToken cancellationToken)
        {
            // Checked before a context is made: a skip below 0 or a take below 1 is a bug in the caller, not an empty page
            if (skip < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(skip), skip, "The number of runs to skip cannot be negative.");
            }

            if (take < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(take), take, "At least one run must be taken.");
            }

            using (DashboardDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken))
            {
                IQueryable<ScanRun> matching = Filter(context.ScanRuns.AsNoTracking(), filter);

                // Two counts rather than the page's length, since the page holds at most 50 of them: MatchingCount for the
                // paginator and "3 of 14 scan runs", TotalCount for the "of 14" (decision 12). Neither joins the
                // repository, as every run has one (RepoScanner's foreign key).
                int matchingCount = await matching.CountAsync(cancellationToken);
                int totalCount = await context.ScanRuns.CountAsync(cancellationToken);

                // Newest first, the highest Id on a tie, so rows never swap places between re-reads (decision 2).
                // RepoScanner indexes (RepositoryId, StartedUtc) for the repository filter.
                List<ScanRunRow> rows = await matching
                    .OrderByDescending(run => run.StartedUtc)
                    .ThenByDescending(run => run.Id)
                    .Skip(skip)
                    .Take(take)
                    .Join(
                        context.Repositories.AsNoTracking(),
                        run => run.RepositoryId,
                        repository => repository.Id,
                        (run, repository) => new ScanRunRow(
                            run.Id,
                            repository.Id,
                            repository.AzureDevOpsId,
                            repository.ProjectName,
                            repository.Name,
                            run.Status,
                            run.StartedUtc,
                            run.CompletedUtc))
                    .ToListAsync(cancellationToken);

                return new ScanRunPage(rows, matchingCount, totalCount);
            }
        }

        // Every repository, not only those with runs, so the select matches Repositories (decisions 9 and 10)
        public async Task<IReadOnlyList<RepositoryOption>> ListRepositoriesAsync(CancellationToken cancellationToken)
        {
            using (DashboardDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken))
            {
                List<RepositoryOption> options = await context.Repositories.AsNoTracking()
                    .Select(repository => new RepositoryOption(repository.Id, repository.AzureDevOpsId, repository.ProjectName, repository.Name))
                    .ToListAsync(cancellationToken);

                // Sorted here rather than in SQL, as RepositoryListQueries sorts, so the options come in Repositories' order
                // whatever the database's collation, and never swap places between re-reads (Issue 3 design, decision 13)
                return options
                    .OrderBy(option => option.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(option => option.ProjectName, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(option => option.AzureDevOpsId)
                    .ToList();
            }
        }

        // The runs the filter lets through: the one repository if one is chosen, and any of the statuses if any are chosen
        // (decisions 10 and 11). Status is stored as text, and EF Core applies that conversion to each status in the list.
        private static IQueryable<ScanRun> Filter(IQueryable<ScanRun> runs, ScanRunFilter filter)
        {
            IQueryable<ScanRun> filtered = runs;

            if (filter.RepositoryId is int repositoryId)
            {
                filtered = filtered.Where(run => run.RepositoryId == repositoryId);
            }

            // No statuses means every status, so no condition at all (decision 10)
            if (filter.Statuses.Count > 0)
            {
                filtered = filtered.Where(run => filter.Statuses.Contains(run.Status));
            }

            return filtered;
        }
    }
}
