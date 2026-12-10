using System;

namespace Dashboard.Data
{
    // One row of the Findings page: a finding and the repository it belongs to, whose Azure DevOps ID is the Repository
    // cell's tooltip, with the state worked out at the time of the read (Issue 5 design, decisions 9 and 11). Every date
    // is UTC although the database gives it back with no Kind. SuppressedUntilUtc is the stored date, so an expired false
    // positive, whose State is Open, still has it.
    public sealed record FindingRow(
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
        FindingState State,
        DateTime? SuppressedUntilUtc);
}
