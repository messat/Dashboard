namespace Dashboard.Data
{
    // What became of one triage change (Issue 5 design, decisions 41 and 46). Saved: the change and its event are in the
    // database. Changed: the finding was no longer in the state the page showed, so nothing was saved, and the page shows its
    // latest state. Failed: the save did not happen, and why is in the log.
    public enum TriageOutcome
    {
        Saved,
        Changed,
        Failed
    }
}
