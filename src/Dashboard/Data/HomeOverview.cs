using System.Collections.Generic;

namespace Dashboard.Data
{
    // What the Home page reads, in one go: every repository as Repositories reads it, with its newest scan run and its open
    // findings per severity, in Repositories' order, and the open findings per type. The counts come from one grouped query,
    // so the types add up to the same total as the severities (Issue 6 design, decision 3).
    public sealed record HomeOverview(
        IReadOnlyList<RepositorySummary> Repositories,
        int OpenSecrets,
        int OpenPackages,
        int OpenCodePatterns);
}
