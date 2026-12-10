using System;

namespace Dashboard.Data
{
    // A repository's newest scan run: the newest StartedUtc, the highest Id on a tie (Issue 3 design, decision 8). Its Id
    // is what Scan now's Requested state compares (decision 5).
    public sealed record LatestScan(int Id, ScanRunStatus Status, DateTime StartedUtc);

    // One row of the Repositories page: the repository, its latest scan run if it has one, and its open findings per
    // severity (Issue 3 design, decision 23)
    public sealed record RepositorySummary(
        int Id,
        Guid AzureDevOpsId,
        string ProjectName,
        string Name,
        string DefaultBranch,
        LatestScan? LatestScan,
        int OpenCritical,
        int OpenHigh,
        int OpenMedium,
        int OpenLow)
    {
        // A row from a scan of a local folder, which Azure DevOps does not have, so it gets no Scan now button (decision 9a)
        public bool IsLocal
        {
            get
            {
                return string.Equals(ProjectName, Repository.LocalProjectName, StringComparison.Ordinal);
            }
        }
    }
}
