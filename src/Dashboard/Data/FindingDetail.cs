using System;
using System.Collections.Generic;

namespace Dashboard.Data
{
    // One line of a finding's history on its own page: a row of FindingEvents, without the scan that caused it, which the
    // page does not show (Issue 5 design, decision 37). OccurredUtc is UTC although the database gives it back with no Kind.
    public sealed record FindingEventRow(int Id, FindingEventType EventType, DateTime OccurredUtc, string Actor, string? Detail);

    // One finding with everything its own page draws: every mapped column, the repository it belongs to, whether another
    // repository has the same name and project, and its events, newest first (Issue 5 design, decisions 9, 11 and 34 to 37).
    // The state is worked out at the time of the read, as a grid row's is. Every date is UTC although the database gives it
    // back with no Kind. There is no member for the secret's hash or the scanner's fingerprint, which the model never maps
    // (decision 5), so the page cannot show them by mistake.
    public sealed record FindingDetail(
        int Id,
        Severity Severity,
        ScannerType ScannerType,
        string RuleId,
        string FilePath,
        int? LineNumber,
        string Message,
        string? MaskedPreview,
        string? PackageName,
        string? PackageVersion,
        string? AdvisoryUrl,
        FindingStatus Status,
        FindingState State,
        DateTime FirstSeenUtc,
        DateTime LastSeenUtc,
        DateTime? ResolvedUtc,
        DateTime? SuppressedUntilUtc,
        string? SuppressedBy,
        string? SuppressionReason,
        int RepositoryId,
        Guid AzureDevOpsId,
        string ProjectName,
        string RepositoryName,
        string DefaultBranch,
        bool IsTwin,
        IReadOnlyList<FindingEventRow> Events);
}
