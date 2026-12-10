using System;

namespace Dashboard.Data
{
    // A row of RepoScanner's ScanRuns table. Only the columns the dashboard reads (Issue 1 design, decision 7): the
    // run's status and start time, for the Repositories page and the Scan now button (#87, #90), and its end time, for
    // the Scan activity page (#131).
    public sealed class ScanRun
    {
        public int Id { get; set; }

        public int RepositoryId { get; set; }

        public ScanRunStatus Status { get; set; }

        public DateTime StartedUtc { get; set; }

        // Empty while the run is Running, as RepoScanner's ScanRun says, so every Running run has none. The Scan activity
        // page's Duration is this minus StartedUtc, and a run with none shows no Duration (Issue 4 design, decision 7).
        // Mapped by convention as an optional column, as RepoScanner's ScanRunConfiguration maps it, so there is no new
        // migration and ScanDatabaseSchema.ExpectedMigration stays as it is (Issue 4 design, decision 8).
        public DateTime? CompletedUtc { get; set; }
    }
}
