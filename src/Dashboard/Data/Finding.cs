using System;

namespace Dashboard.Data
{
    // A row of RepoScanner's Findings table: one problem in one repository, kept across scans, each scan updating the same
    // row. One class for all three scanners, so the columns only one of them uses are optional (RepoScanner ADR-010). It
    // holds every column the dashboard shows or changes (Issue 5 design, decision 5); the Repositories page still counts
    // by Severity and Status alone (Issue 3 design, decision 24).
    //
    // Fingerprint and SecretHash are deliberately not here. The fingerprint is the scanner's own key and nothing shows it.
    // An unsalted SHA-256 of a short or common secret can be recovered by hashing guesses (RepoScanner ADR-023), so the
    // hash is left out of the model and no page can show it by mistake (Issue 5 design, decision 5).
    public sealed class Finding
    {
        public int Id { get; set; }

        public int RepositoryId { get; set; }

        public ScannerType ScannerType { get; set; }

        // SEC001, PKG001, CP001 and so on
        public string RuleId { get; set; } = string.Empty;

        public Severity Severity { get; set; }

        // Relative to the repository root
        public string FilePath { get; set; } = string.Empty;

        // For display only; not part of the scanner's fingerprint
        public int? LineNumber { get; set; }

        public string Message { get; set; } = string.Empty;

        // Secret findings only. The raw secret value is never stored anywhere.
        public string? MaskedPreview { get; set; }

        // Package findings only
        public string? PackageName { get; set; }

        public string? PackageVersion { get; set; }

        public string? AdvisoryUrl { get; set; }

        // The scanner owns the status; the dashboard changes it only with a triage action, and the state a page shows is
        // worked out from this and SuppressedUntilUtc (Issue 5 design, decision 9)
        public FindingStatus Status { get; set; }

        public DateTime FirstSeenUtc { get; set; }

        public DateTime LastSeenUtc { get; set; }

        public DateTime? ResolvedUtc { get; set; }

        // ADR-019: empty on a Suppressed finding means suppressed permanently
        public DateTime? SuppressedUntilUtc { get; set; }

        public string? SuppressedBy { get; set; }

        // ADR-019: mandatory when Suppressed, and the database refuses a suppression without one
        // (CK_Findings_SuppressionReason, Issue 5 design, decision 7)
        public string? SuppressionReason { get; set; }
    }
}
