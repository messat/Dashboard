using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Dashboard.Data
{
    // Reads the Repositories page's rows. As RepositoryQueries: each call makes its own short-lived context, since a
    // circuit can last for hours and a DbContext is not safe for concurrent use, and reads without tracking (Issue 1
    // design, decisions 8 and 9; Issue 3 design, decision 23). The clock is injected, since whether a false positive still
    // counts as open depends on it (Issue 5 design, decisions 9 and 10).
    public sealed class RepositoryListQueries : IRepositoryListQueries
    {
        private readonly IDbContextFactory<DashboardDbContext> _contextFactory;
        private readonly TimeProvider _clock;

        public RepositoryListQueries(IDbContextFactory<DashboardDbContext> contextFactory, TimeProvider clock)
        {
            _contextFactory = contextFactory;
            _clock = clock;
        }

        // The read Home shares, moved to RepositoryOverview rather than copied, so a repository's counts on Repositories and
        // on Home come from the same code (Issue 6 design, decision 3)
        public async Task<IReadOnlyList<RepositorySummary>> ListAsync(CancellationToken cancellationToken)
        {
            // One reading of the clock for the whole call (Issue 5 design, decision 9)
            DateTime nowUtc = _clock.GetUtcNow().UtcDateTime;

            using (DashboardDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken))
            {
                HomeOverview overview = await RepositoryOverview.ReadAsync(context, nowUtc, cancellationToken);
                return overview.Repositories;
            }
        }

        public async Task<Repository?> GetAsync(int id, CancellationToken cancellationToken)
        {
            using (DashboardDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken))
            {
                return await context.Repositories.AsNoTracking().SingleOrDefaultAsync(repository => repository.Id == id, cancellationToken);
            }
        }
    }
}
