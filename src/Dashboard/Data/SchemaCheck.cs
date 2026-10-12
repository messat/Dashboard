using System.Threading;
using System.Threading.Tasks;
using Dashboard.Configuration;
using Microsoft.Extensions.Options;

namespace Dashboard.Data
{
    // Run once at start-up, before anything is served: the dashboard's copy of the model must match the schema the
    // database is at, or the app stops with one line saying what to do (Issue 1 design, decisions 10 to 12; DASH-ADR-001)
    public sealed class SchemaCheck
    {
        private readonly IMigrationHistory _history;
        private readonly DatabaseOptions _options;

        public SchemaCheck(IMigrationHistory history, IOptions<DatabaseOptions> options)
        {
            _history = history;
            _options = options.Value;
        }

        // Returns the migration the database is at. A database that cannot be read throws
        // ScanDatabaseUnavailableException from the history, unchanged.
        public async Task<string> CheckAsync(CancellationToken cancellationToken)
        {
            string? newest = await _history.GetNewestMigrationAsync(cancellationToken);

            if (newest is null)
            {
                // EF Core answers the same for a database with no migrations, one that does not exist, and one this login
                // cannot open (SQL Server error 4060), so the line names all three
                throw new ScanDatabaseSchemaException(
                    $"no migrations are applied to {_options.DatabaseName()}: it has none, does not exist, or this login cannot open it. "
                    + "Run RepoScanner's dotnet ef database update, or give this login access to it");
            }

            if (newest != ScanDatabaseSchema.ExpectedMigration)
            {
                throw new ScanDatabaseSchemaException(
                    $"the database is at migration {newest}; the dashboard was written for {ScanDatabaseSchema.ExpectedMigration}. "
                    + "Check src/Dashboard/Data against RepoScanner's migrations, then update ScanDatabaseSchema.ExpectedMigration");
            }

            return newest;
        }
    }
}
