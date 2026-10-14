namespace Dashboard.Components.Pages
{
    // What a row's Scan now cell shows: the button in one of its four states, or None for a local folder's row, which
    // has no button (Issue 3 design, decisions 9 and 9a)
    public enum ScanButtonState
    {
        ScanNow,
        Sending,
        Requested,
        Running,
        None
    }
}
