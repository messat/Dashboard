using System;

namespace Dashboard.Data
{
    // One row of the Scan activity page: a scan run and the repository it belongs to, which the Repository cell draws and
    // whose Azure DevOps ID is its tooltip (Issue 4 design, decisions 4 and 9). CompletedUtc is null while the run is
    // Running (decision 7).
    public sealed record ScanRunRow(
        int Id,
        int RepositoryId,
        Guid AzureDevOpsId,
        string ProjectName,
        string RepositoryName,
        ScanRunStatus Status,
        DateTime StartedUtc,
        DateTime? CompletedUtc);
}
