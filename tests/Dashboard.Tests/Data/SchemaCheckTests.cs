using System;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Configuration;
using Dashboard.Data;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Dashboard.Tests.Data
{
    // The start-up check that keeps the dashboard's copy of the model in step with RepoScanner's schema (DASH-ADR-001),
    // with the design's decision 12 wording
    [TestFixture]
    public class SchemaCheckTests
    {
        private static readonly IOptions<DatabaseOptions> LocalDatabase = Options.Create(new DatabaseOptions
        {
            ConnectionString = @"Server=.\SQLEXPRESS;Database=RepoScanner;Trusted_Connection=True;TrustServerCertificate=True"
        });

        [Test]
        public async Task CheckAsync_AtTheExpectedMigration_ReturnsIt()
        {
            SchemaCheck check = new SchemaCheck(FakeMigrationHistory.Returning("20260924190222_InitialCreate"), LocalDatabase);

            string migrationId = await check.CheckAsync(CancellationToken.None);

            Assert.That(migrationId, Is.EqualTo("20260924190222_InitialCreate"));
        }

        [Test]
        public void CheckAsync_AtAnotherMigration_SaysBothAndWhatToDo()
        {
            SchemaCheck check = new SchemaCheck(FakeMigrationHistory.Returning("20261001000000_AddSuppressionIndex"), LocalDatabase);

            ScanDatabaseSchemaException? exception = Assert.ThrowsAsync<ScanDatabaseSchemaException>(() => check.CheckAsync(CancellationToken.None));

            Assert.That(exception!.Message, Is.EqualTo(
                "the database is at migration 20261001000000_AddSuppressionIndex; the dashboard was written for 20260924190222_InitialCreate. "
                + "Check src/Dashboard/Data against RepoScanner's migrations, then update ScanDatabaseSchema.ExpectedMigration"));
        }

        [Test]
        public void CheckAsync_WithNoMigrationApplied_SaysToApplyRepoScannersFirst()
        {
            SchemaCheck check = new SchemaCheck(FakeMigrationHistory.Returning(null), LocalDatabase);

            ScanDatabaseSchemaException? exception = Assert.ThrowsAsync<ScanDatabaseSchemaException>(() => check.CheckAsync(CancellationToken.None));

            Assert.That(exception!.Message, Is.EqualTo("no migrations are applied to RepoScanner. Run RepoScanner's dotnet ef database update first"));
        }

        [Test]
        public void CheckAsync_WhenTheDatabaseIsUnreachable_LetsTheFailureThrough()
        {
            ScanDatabaseUnavailableException unreachable = new ScanDatabaseUnavailableException(@".\SQLEXPRESS/RepoScanner: A network-related error occurred", new InvalidOperationException("inner"));
            SchemaCheck check = new SchemaCheck(FakeMigrationHistory.Throwing(unreachable), LocalDatabase);

            ScanDatabaseUnavailableException? exception = Assert.ThrowsAsync<ScanDatabaseUnavailableException>(() => check.CheckAsync(CancellationToken.None));

            Assert.That(exception, Is.SameAs(unreachable));
        }
    }
}
