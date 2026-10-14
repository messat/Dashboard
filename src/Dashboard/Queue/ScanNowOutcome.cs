namespace Dashboard.Queue
{
    // What became of one Scan now click. The page shows the toast and Requested for Sent, and the send-failed message
    // bar for NotSent; why it was not sent is in the log (Issue 3 design, decisions 3 and 21).
    public enum ScanNowOutcome
    {
        Sent,
        NotSent
    }
}
