using System;
using System.Collections.Generic;

namespace Dashboard.Data
{
    // The Findings page's filters (Issue 5 design, decisions 11, 16 and 26). A null RepositoryId means every repository,
    // no Severities means every severity, no Types means every type, a null State means All, and a null or blank Search
    // means no search.
    //
    // Compare two filters by their members and the sequences in Severities and Types, never with ==: a record compares a
    // list member by reference, so two filters holding equal lists are not equal.
    public sealed record FindingFilter(
        int? RepositoryId,
        IReadOnlyList<Severity> Severities,
        IReadOnlyList<ScannerType> Types,
        FindingState? State,
        string? Search)
    {
        // What the page shows when it opens with no address: Open findings of every repository, severity and type. A
        // convenient instance, not something to compare against.
        public static FindingFilter Default { get; } = new FindingFilter(null, Array.Empty<Severity>(), Array.Empty<ScannerType>(), FindingState.Open, null);
    }
}
