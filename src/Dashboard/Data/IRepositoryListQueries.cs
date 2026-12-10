using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Dashboard.Data
{
    // What the Repositories page reads. The page depends on this, not on the context, so bUnit tests give it a fake
    // (Issue 3 design, decision 23).
    public interface IRepositoryListQueries
    {
        // One summary per repository, by name, then project, then Azure DevOps ID, so rows never swap places between
        // re-reads (decision 13)
        Task<IReadOnlyList<RepositorySummary>> ListAsync(CancellationToken cancellationToken);

        // The row as it is now, for building Scan now's request at the moment of the click (decision 18). Null when
        // there is no such row.
        Task<Repository?> GetAsync(int id, CancellationToken cancellationToken);
    }
}
