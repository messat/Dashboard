using System.Threading;
using System.Threading.Tasks;

namespace Dashboard.Data
{
    // What the Home page reads. The page depends on this, not on the context, so bUnit tests give it a fake (Issue 6 design,
    // decision 3).
    public interface IHomeQueries
    {
        // Every repository with its newest run and open findings, and the open findings per type, as one consistent read
        Task<HomeOverview> ReadAsync(CancellationToken cancellationToken);
    }
}
