namespace Dashboard.Components.Shared
{
    // The Findings page as the person last left it in this browser tab: the address a finding's own page goes back to, with
    // the filters the person had set (Issue 5 design, decision 35; Components.dc.html, "Back keeps the previous filters").
    // One per circuit, since a circuit is a tab: the Findings page tells it its address each time it opens and each time it
    // writes the URL, and the finding's page reads it for its breadcrumb. Nothing is kept for a person who opened a
    // finding from a pasted link, who goes back to the bare list.
    public sealed class FindingsListAddress
    {
        // What a finding opened from a pasted link goes back to, with no list visited first
        private const string BareList = "/findings";

        public string Address { get; private set; } = BareList;

        // The address relative to the base, as NavigationManager.ToBaseRelativePath gives it, such as
        // "findings?severity=Critical". Kept as a path on this site however many slashes it starts with, since the finding's
        // page follows it as a link and it must never name another site. Backslashes are taken off with the slashes: browsers
        // read a backslash in a link as a slash, so "/\host" would name another site as "//host" does (Issue 5 design,
        // decision 35).
        public void Remember(string relativeAddress)
        {
            Address = "/" + relativeAddress.TrimStart('/', '\\');
        }
    }
}
