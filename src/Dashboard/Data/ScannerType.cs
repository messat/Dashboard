namespace Dashboard.Data
{
    // RepoScanner's ScannerType, copied with its comments (DASH-ADR-001): the names are what the database stores as text,
    // so a value is never renamed here alone (Issue 5 design, decision 6).
    // The three scanners in the one scanner image (ADR-009)
    public enum ScannerType
    {
        // Hard-coded secrets, rules SEC001 onwards
        Secret,

        // Vulnerable NuGet packages, rule PKG001
        Package,

        // Insecure code patterns, rules CP001 onwards (ADR-018)
        CodePattern
    }
}
