namespace Dashboard.Data
{
    // RepoScanner's ScanRunStatus, copied (DASH-ADR-001): the names are what the database stores as text, so a value is
    // never renamed here alone
    public enum ScanRunStatus
    {
        Running,
        Completed,
        PartiallyCompleted,
        Failed
    }
}
