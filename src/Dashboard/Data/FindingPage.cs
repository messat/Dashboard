using System.Collections.Generic;

namespace Dashboard.Data
{
    // One page of the Findings page's rows and the two counts beside it (Issue 5 design, decision 11). MatchingCount is
    // every finding that matches the filter, not only this page's, and TotalCount is every finding whatever its state, so
    // the page can write "25 findings, filtered from 41" and know whether to show the paginator.
    public sealed record FindingPage(IReadOnlyList<FindingRow> Rows, int MatchingCount, int TotalCount);
}
