using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Configuration;
using Dashboard.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Dashboard.Tests.Data
{
    // Reading the newest migration in __EFMigrationsHistory, the table RepoScanner's migrations write (Issue 1 design,
    // Start-up checks), against SQLite so no SQL Server is needed
    [TestFixture]
    public class SqlMigrationHistoryTests
    {
        private const string CreateHistoryTable = "CREATE TABLE \"__EFMigrationsHistory\" (\"MigrationId\" TEXT NOT NULL PRIMARY KEY, \"ProductVersion\" TEXT NOT NULL)";

        private static readonly IOptions<DatabaseOptions> LocalDatabase = Options.Create(new DatabaseOptions
        {
            ConnectionString = @"Server=.\SQLEXPRESS;Database=RepoScanner;Trusted_Connection=True;TrustServerCertificate=True"
        });

        // RepoScanner's migrations never applied: EnsureCreated makes the model's tables, not the history table
        [Test]
        public async Task GetNewestMigrationAsync_WithoutTheTable_ReturnsNull()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SqlMigrationHistory history = new SqlMigrationHistory(database.CreateFactory(), LocalDatabase);

                string? newest = await history.GetNewestMigrationAsync(CancellationToken.None);

                Assert.That(newest, Is.Null);
            }
        }

        [Test]
        public async Task GetNewestMigrationAsync_WithAnEmptyTable_ReturnsNull()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                database.Execute(CreateHistoryTable);
                SqlMigrationHistory history = new SqlMigrationHistory(database.CreateFactory(), LocalDatabase);

                string? newest = await history.GetNewestMigrationAsync(CancellationToken.None);

                Assert.That(newest, Is.Null);
            }
        }

        // Once RepoScanner adds a migration, the newest by ID is the one compared, whatever order the rows were written
        // in (Issue 1 plan, Review Focus 4)
        [Test]
        public async Task GetNewestMigrationAsync_WithRowsOutOfOrder_ReturnsTheNewestById()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                database.Execute(CreateHistoryTable);
                database.Execute("INSERT INTO \"__EFMigrationsHistory\" VALUES ('20261001000000_AddSuppressionIndex', '10.0.12')");
                database.Execute("INSERT INTO \"__EFMigrationsHistory\" VALUES ('20260924190222_InitialCreate', '10.0.12')");
                SqlMigrationHistory history = new SqlMigrationHistory(database.CreateFactory(), LocalDatabase);

                string? newest = await history.GetNewestMigrationAsync(CancellationToken.None);

                Assert.That(newest, Is.EqualTo("20261001000000_AddSuppressionIndex"));
            }
        }

        // A database that cannot be read names the server and database from the settings, never the password (Issue 1
        // plan, Review Focus 2). SQLite stands in: a file that exists but is not a database fails as an unreachable SQL
        // Server does, with a DbException.
        [Test]
        public void GetNewestMigrationAsync_WhenUnreachable_NamesServerAndDatabaseButNotThePassword()
        {
            string notADatabase = Path.GetTempFileName();
            File.WriteAllText(notADatabase, "This file is not a SQLite database, so opening it as one fails.");
            try
            {
                DbContextOptions<DashboardDbContext> unreadable = new DbContextOptionsBuilder<DashboardDbContext>()
                    .UseSqlite($"Data Source={notADatabase};Pooling=False")
                    .Options;
                IOptions<DatabaseOptions> withPassword = Options.Create(new DatabaseOptions
                {
                    ConnectionString = @"Server=.\SQLEXPRESS;Database=RepoScanner;User ID=dashboard;Password=Secret-0001"
                });
                SqlMigrationHistory history = new SqlMigrationHistory(new TestDbContextFactory(unreadable), withPassword);

                ScanDatabaseUnavailableException? exception = Assert.ThrowsAsync<ScanDatabaseUnavailableException>(() => history.GetNewestMigrationAsync(CancellationToken.None));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(exception!.Message, Does.StartWith(@".\SQLEXPRESS/RepoScanner: "));
                    Assert.That(exception.Message, Does.Not.Contain("\n"));
                    Assert.That(exception.Message, Does.Not.Contain("Secret-0001"));
                    Assert.That(exception.InnerException, Is.Not.Null);
                }
            }
            finally
            {
                File.Delete(notADatabase);
            }
        }
    }
}
