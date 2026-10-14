namespace Dashboard.Data
{
    // RepoScanner's FindingStatus, copied with its comments (DASH-ADR-001): the names are what the database stores as
    // text, so a value is never renamed here alone.
    // The state of a finding, kept on the Finding row across scans (ADR-019)
    public enum FindingStatus
    {
        // Found and not dealt with
        Open,

        // No longer found by a scan, or resolved by a developer in the dashboard
        Resolved,

        // Dismissed in the dashboard with a reason, until SuppressedUntilUtc or permanently
        Suppressed
    }
}
