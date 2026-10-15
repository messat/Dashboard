using System;
using System.Collections.Generic;
using System.Linq;
using Dashboard.Data;

namespace Dashboard.Tests.Data
{
    // Scan runs of the six sample repositories, for the Scan activity page's tests, so each row carries the name, project and
    // Azure DevOps ID the local database has (Issue 4 design, decisions 4 and 9)
    internal static class SampleScanRuns
    {
        // The six sample repositories as the select lists them: by name, then project, then Azure DevOps ID, as
        // ListRepositoriesAsync gives them (decision 10)
        public static IReadOnlyList<RepositoryOption> Options()
        {
            return SampleRepositories.Summaries()
                .Select(summary => new RepositoryOption(summary.Id, summary.AzureDevOpsId, summary.ProjectName, summary.Name))
                .ToList();
        }

        // A run of the sample repository with this Id
        public static ScanRunRow Run(int id, int repositoryId, ScanRunStatus status, DateTime startedUtc, DateTime? completedUtc)
        {
            Repository repository = SampleRepositories.WithId(repositoryId);
            return new ScanRunRow(id, repository.Id, repository.AzureDevOpsId, repository.ProjectName, repository.Name, status, startedUtc, completedUtc);
        }

        // One page holding these rows, all of the runs that match, out of totalCount runs in all. A test that needs more
        // matching runs than the page holds sets MatchingCount with "with".
        public static ScanRunPage PageOf(int totalCount, params ScanRunRow[] rows)
        {
            return new ScanRunPage(rows, rows.Length, totalCount);
        }
    }
}
