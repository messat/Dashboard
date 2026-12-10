namespace Dashboard.Data
{
    // RepoScanner's Severity, copied with its comment (DASH-ADR-001): the names are what the database stores as text, so
    // a value is never renamed here alone.
    // How serious a finding is. Package findings map the advisory's severity onto these (task #45).
    public enum Severity
    {
        Low,
        Medium,
        High,
        Critical
    }
}
