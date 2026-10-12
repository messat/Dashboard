using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Dashboard.Data
{
    // Reads __EFMigrationsHistory, the table RepoScanner's migrations write one row to each (Issue 1 design, Start-up
    // checks). EF Core's GetAppliedMigrationsAsync checks the table exists first and returns nothing when it does not,
    // and reading it needs no more than db_datareader (RepoScanner ADR-008).
    public sealed class SqlMigrationHistory : IMigrationHistory
    {
        private readonly IDbContextFactory<DashboardDbContext> _contextFactory;
        private readonly DatabaseOptions _options;

        public SqlMigrationHistory(IDbContextFactory<DashboardDbContext> contextFactory, IOptions<DatabaseOptions> options)
        {
            _contextFactory = contextFactory;
            _options = options.Value;
        }

        public async Task<string?> GetNewestMigrationAsync(CancellationToken cancellationToken)
        {
            try
            {
                using (DashboardDbContext context = await _contextFactory.CreateDbContextAsync(cancellationToken))
                {
                    IEnumerable<string> applied = await context.Database.GetAppliedMigrationsAsync(cancellationToken);

                    // Migration IDs start with a timestamp, so the newest is the greatest; compared here rather than
                    // trusting the order the rows come back in
                    return applied.OrderBy(migrationId => migrationId, StringComparer.Ordinal).LastOrDefault();
                }
            }
            catch (DbException exception)
            {
                // Named by server and database only: the connection string may hold a password (decision 12)
                throw new ScanDatabaseUnavailableException($"{_options.ServerName()}/{_options.DatabaseName()}: {FirstLine(exception.Message)}", exception);
            }
        }

        // SQL Server's messages can run to several lines; the start-up line is one
        private static string FirstLine(string message)
        {
            return message.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? string.Empty;
        }
    }
}
