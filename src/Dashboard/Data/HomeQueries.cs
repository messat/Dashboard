using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Dashboard.Data
{
    // Reads the Home page's overview. As RepositoryListQueries: each call makes its own short-lived context, since a circuit
    // can last for hours and a DbContext is not safe for concurrent use, and reads without tracking. The clock is injected,
    // since whether a false positive still counts as open depends on it (Issue 6 design, decisions 3 and 4).
    public sealed class HomeQueries : IHomeQueries
    {
        private readonly IDbContextFactory<DashboardDbContext> _contextFactory;
        private readonly TimeProvider _clock;

        public HomeQueries(IDbContextFactory<DashboardDbContext> contextFactory, TimeProvider clock)
        {
            _contextFactory = contextFactory;
            _clock = clock;
        }

        public async Task<HomeOverview> ReadAsync(CancellationToken cancellationToken)
        {
            // One reading of the clock for the whole call (Issue 5 design, decision 9)
            DateTime nowUtc = _clock.GetUtcNow().UtcDateTime;

            using (DashboardDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken))
            {
                return await RepositoryOverview.ReadAsync(context, nowUtc, cancellationToken);
            }
        }
    }
}
