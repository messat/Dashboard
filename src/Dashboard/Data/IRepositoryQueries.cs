using System.Threading;
using System.Threading.Tasks;

namespace Dashboard.Data
{
    // What the pages read about repositories. Pages depend on this, not on the context, so bUnit tests give them a fake.
    public interface IRepositoryQueries
    {
        // The number of rows in Repositories: every repository the scanner has scanned at least once
        Task<int> CountAsync(CancellationToken cancellationToken);
    }
}
