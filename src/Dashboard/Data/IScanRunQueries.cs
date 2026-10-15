using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Dashboard.Data
{
    // What the Scan activity page reads. The page depends on this, not on the context, so bUnit tests give it a fake
    // (Issue 4 design, decision 9).
    public interface IScanRunQueries
    {
        // One page of the runs that match the filter, newest StartedUtc first and the highest Id first on a tie, so rows
        // never swap places between re-reads (decision 2), with the count of every match and of every run. Throws
        // ArgumentOutOfRangeException for a skip below 0 or a take below 1.
        Task<ScanRunPage> ListAsync(ScanRunFilter filter, int skip, int take, CancellationToken cancellationToken);

        // Every repository, with or without runs, by name, then project, then Azure DevOps ID, as Repositories sorts them
        // (decisions 9 and 10)
        Task<IReadOnlyList<RepositoryOption>> ListRepositoriesAsync(CancellationToken cancellationToken);
    }
}
