using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Dashboard.Data
{
    // Reads Repositories for the pages. A Blazor Server circuit can last for hours and a DbContext is not safe for
    // concurrent use, so each query makes its own short-lived context (Issue 1 design, decision 9), and reads without
    // tracking, since the dashboard writes nothing in Issues 1 and 2 (decision 8).
    public sealed class RepositoryQueries : IRepositoryQueries
    {
        private readonly IDbContextFactory<DashboardDbContext> _contextFactory;

        public RepositoryQueries(IDbContextFactory<DashboardDbContext> contextFactory)
        {
            _contextFactory = contextFactory;
        }

        public async Task<int> CountAsync(CancellationToken cancellationToken)
        {
            using (DashboardDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken))
            {
                return await context.Repositories.AsNoTracking().CountAsync(cancellationToken);
            }
        }
    }
}
