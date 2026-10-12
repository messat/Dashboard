using System;
using Dashboard.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Dashboard.Tests.Data
{
    // An in-memory SQLite database holding the dashboard's model, as RepoScanner's tests use one for theirs, so the data
    // tests need no SQL Server (Issue 1 design, decision 18). The connection stays open for the test, since an
    // in-memory database lasts only as long as its connection.
    internal sealed class SqliteTestDatabase : IDisposable
    {
        private readonly SqliteConnection _connection;

        public SqliteTestDatabase()
        {
            _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=True");
            _connection.Open();
            Options = new DbContextOptionsBuilder<DashboardDbContext>().UseSqlite(_connection).Options;

            // Only in tests: the app itself never creates a table (DASH-ADR-001)
            using (DashboardDbContext context = new DashboardDbContext(Options))
            {
                context.Database.EnsureCreated();
            }
        }

        public DbContextOptions<DashboardDbContext> Options { get; }

        public IDbContextFactory<DashboardDbContext> CreateFactory()
        {
            return new TestDbContextFactory(Options);
        }

        public void Execute(string sql)
        {
            using (SqliteCommand command = _connection.CreateCommand())
            {
                command.CommandText = sql;
                command.ExecuteNonQuery();
            }
        }

        public object? Scalar(string sql)
        {
            using (SqliteCommand command = _connection.CreateCommand())
            {
                command.CommandText = sql;
                return command.ExecuteScalar();
            }
        }

        public void Dispose()
        {
            _connection.Dispose();
        }
    }

    // The factory the app's classes take, over whatever options a test gives it: SqliteTestDatabase's, or a database
    // that cannot be opened
    internal sealed class TestDbContextFactory : IDbContextFactory<DashboardDbContext>
    {
        private readonly DbContextOptions<DashboardDbContext> _options;

        public TestDbContextFactory(DbContextOptions<DashboardDbContext> options)
        {
            _options = options;
        }

        public DashboardDbContext CreateDbContext()
        {
            return new DashboardDbContext(_options);
        }
    }
}
