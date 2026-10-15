using System;
using System.Collections.Generic;

namespace Dashboard.Data
{
    // The Scan activity page's two filters (Issue 4 design, decisions 10 and 11). A null RepositoryId means every
    // repository, and no Statuses means every status.
    //
    // Compare two filters by their RepositoryId and the sequence in Statuses, never with ==: a record compares a list
    // member by reference, so two filters holding equal lists are not equal.
    public sealed record ScanRunFilter(int? RepositoryId, IReadOnlyList<ScanRunStatus> Statuses)
    {
        // Every run: no repository and no status chosen. A convenient instance, not something to compare against.
        public static ScanRunFilter All { get; } = new ScanRunFilter(null, Array.Empty<ScanRunStatus>());
    }
}
