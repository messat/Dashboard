namespace Dashboard.Data
{
    // RepoScanner's FindingEventType, copied with its comments (DASH-ADR-001): the names are what the database stores as
    // text, so a value is never renamed here alone (Issue 5 design, decision 6).
    // A change in a finding's life. Events are only ever added, never deleted, so together they are the finding's audit
    // trail (ADR-019).
    public enum FindingEventType
    {
        // The scanner found it for the first time
        Detected,

        // The scanner no longer found it, or a developer resolved it
        Resolved,

        // The scanner found a resolved finding again
        Reopened,

        // A developer suppressed it in the dashboard
        Suppressed,

        // Its suppression reached SuppressedUntilUtc and it returned to Open
        SuppressionExpired
    }
}
