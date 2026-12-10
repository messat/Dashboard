using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Dashboard.Data
{
    // The one read behind the repository select on Scan activity and on Findings, so the two lists can never differ
    // (Issue 5 design, decision 11; Issue 4 design, decisions 9 and 10). It takes the caller's context, which the caller
    // made for the call and disposes of, as every query here makes its own.
    public static class RepositoryOptions
    {
        // Every repository, not only those with runs or findings, so the select matches Repositories (Issue 4 design,
        // decisions 9 and 10)
        public static async Task<IReadOnlyList<RepositoryOption>> ListAsync(DashboardDbContext context, CancellationToken cancellationToken)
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
}
