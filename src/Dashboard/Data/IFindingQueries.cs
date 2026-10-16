using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Dashboard.Data
{
    // What the Findings page reads. The page depends on this, not on the context, so bUnit tests give it a fake (Issue 5
    // design, decision 11).
    public interface IFindingQueries
    {
        // One page of the findings that match the filter, the worst severity first, then the most recently seen, then the
        // highest Id, so rows never swap places between re-reads (decision 12), with the count of every match and of every
        // finding. Throws ArgumentOutOfRangeException for a skip below 0 or a take below 1.
        Task<FindingPage> ListAsync(FindingFilter filter, int skip, int take, CancellationToken cancellationToken);

        // Every repository, with or without findings, by name, then project, then Azure DevOps ID, as Repositories and Scan
        // activity list them (decision 11)
        Task<IReadOnlyList<RepositoryOption>> ListRepositoriesAsync(CancellationToken cancellationToken);

        // One finding with its repository and its events, the newest OccurredUtc first, then the highest Id, or null when no
        // finding has this Id: a finding is never deleted, so null means the link was wrong (decisions 11 and 38)
        Task<FindingDetail?> GetAsync(int id, CancellationToken cancellationToken);
    }
}
