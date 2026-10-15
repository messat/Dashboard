using System;

namespace Dashboard.Data
{
    // A row of RepoScanner's FindingEvents table: one change in a finding's life, such as Detected or Suppressed. Only ever
    // added, never changed or deleted, so a finding's events are its audit trail (ADR-019). The dashboard reads them for a
    // finding's history and adds one with each triage change (Issue 5 design, decision 6). There are no navigation
    // properties, as ScanRun has none: a page loads a finding's events by FindingId.
    public sealed class FindingEvent
    {
        public int Id { get; set; }

        public int FindingId { get; set; }

        // The scan that caused the event, empty for an action taken in the dashboard
        public int? ScanRunId { get; set; }

        public FindingEventType EventType { get; set; }

        public DateTime OccurredUtc { get; set; }

        // "scanner", or the name of whoever acted in the dashboard
        public string Actor { get; set; } = string.Empty;

        // For example the suppression reason
        public string? Detail { get; set; }
    }
}
