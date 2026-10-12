using System;

namespace Dashboard.Data
{
    // A row of RepoScanner's ScanRuns table. Only the columns the dashboard reads (Issue 1 design, decision 7): the latest
    // run's status and start time, for the Repositories page and the Scan now button (#87, #90).
    public sealed class ScanRun
    {
        public int Id { get; set; }

        public int RepositoryId { get; set; }

        public ScanRunStatus Status { get; set; }

        public DateTime StartedUtc { get; set; }
    }
}
