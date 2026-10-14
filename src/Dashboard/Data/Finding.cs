namespace Dashboard.Data
{
    // A row of RepoScanner's Findings table. Only the columns the dashboard reads (Issue 1 design, decision 7): enough to
    // count each repository's open findings per severity on the Repositories page (Issue 3 design, decision 24).
    public sealed class Finding
    {
        public int Id { get; set; }

        public int RepositoryId { get; set; }

        public Severity Severity { get; set; }

        // Only Open is counted; the scanner owns the status (Issue 3 design, decision 7)
        public FindingStatus Status { get; set; }
    }
}
