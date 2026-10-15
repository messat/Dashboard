using System.Collections.Generic;

namespace Dashboard.Data
{
    // One page of the Scan activity page's rows and the two counts beside it (Issue 4 design, decisions 9 and 12).
    // MatchingCount is every run that matches the filter, not only this page's, and TotalCount is every run, so the page
    // can write "3 of 14 scan runs" and know whether to show the paginator.
    public sealed record ScanRunPage(IReadOnlyList<ScanRunRow> Rows, int MatchingCount, int TotalCount);
}
