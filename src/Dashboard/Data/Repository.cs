using System;

namespace Dashboard.Data
{
    // A row of RepoScanner's Repositories table, which the scanner adds the first time it scans a repository. Only the
    // columns the dashboard reads (Issue 1 design, decision 7): all five go into Scan now's request (#88).
    public sealed class Repository
    {
        // RepoScanner's LocalScanRunner.LocalProjectName, copied (DASH-ADR-001): a scan with --path keeps the folder
        // under this project, with a made-up Azure DevOps ID, so Scan now leaves such rows alone (Issue 3 design,
        // decision 9a)
        public const string LocalProjectName = "Local";

        public int Id { get; set; }

        // The scanner matches repositories on this, not on Id, so Scan now sends it as repositoryId
        public Guid AzureDevOpsId { get; set; }

        public string ProjectName { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string DefaultBranch { get; set; } = string.Empty;
    }
}
