using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Data;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace Dashboard.Tests.Data
{
    // The Home page's one read on SQLite: every repository with its newest run and its open findings per severity, and the
    // open findings per type, all counted by one rule so every number on the page adds up to the same total (Issue 6
    // design, decisions 3 to 5)
    [TestFixture]
    public class HomeQueriesTests
    {
        // The clock the open count reads: a false positive is judged against it (Issue 5 design, decision 9)
        private static readonly DateTime Now = new DateTime(2026, 10, 16, 12, 0, 0, DateTimeKind.Utc);

        // Every repository, in the order Repositories lists them, including those with nothing open and with no run
        [Test]
        public async Task ReadAsync_GivesEveryRepositoryInRepositoriesOrder()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertScanRun(database, 1, repositoryId: 1, "Completed", "2026-10-15 22:37:00");
                InsertFinding(database, 1, repositoryId: 4, Severity.High, ScannerType.Package);

                HomeOverview overview = await Queries(database).ReadAsync(CancellationToken.None);

                RepositorySummary powerPlatform = overview.Repositories.Single(repository => repository.Id == 2);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(overview.Repositories.Select(repository => repository.Id), Is.EqualTo(SampleRepositories.Summaries().Select(summary => summary.Id)));
                    Assert.That(powerPlatform.LatestScan, Is.Null);
                    Assert.That(powerPlatform.OpenCritical + powerPlatform.OpenHigh + powerPlatform.OpenMedium + powerPlatform.OpenLow, Is.Zero);
                    Assert.That(overview.Repositories.Single(repository => repository.Id == 1).LatestScan, Is.Not.Null);
                }
            }
        }

        [Test]
        public async Task ReadAsync_WithNoRepositories_GivesNoneAndNothingOpen()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                HomeOverview overview = await Queries(database).ReadAsync(CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(overview.Repositories, Is.Empty);
                    Assert.That(overview.OpenSecrets + overview.OpenPackages + overview.OpenCodePatterns, Is.Zero);
                }
            }
        }

        // The newest start, then the highest Id on a tie, as Repositories reads it (Issue 3 design, decision 8)
        [Test]
        public async Task ReadAsync_GivesEachRepositoryItsNewestRun_HighestIdOnATie()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertScanRun(database, 10, repositoryId: 4, "Completed", "2026-10-14 02:00:00");
                InsertScanRun(database, 11, repositoryId: 4, "Failed", "2026-10-15 02:00:00");
                InsertScanRun(database, 21, repositoryId: 1, "Completed", "2026-10-14 05:00:00");
                InsertScanRun(database, 20, repositoryId: 1, "Failed", "2026-10-14 05:00:00");

                HomeOverview overview = await Queries(database).ReadAsync(CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(overview.Repositories.Single(repository => repository.Id == 4).LatestScan, Is.EqualTo(new LatestScan(11, ScanRunStatus.Failed, new DateTime(2026, 10, 15, 2, 0, 0))));
                    Assert.That(overview.Repositories.Single(repository => repository.Id == 1).LatestScan?.Id, Is.EqualTo(21));
                }
            }
        }

        [Test]
        public async Task ReadAsync_CountsOpenBySeverityAndType()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertFinding(database, 1, repositoryId: 4, Severity.Critical, ScannerType.Secret);
                InsertFinding(database, 2, repositoryId: 4, Severity.High, ScannerType.Package);
                InsertFinding(database, 3, repositoryId: 4, Severity.High, ScannerType.CodePattern);
                InsertFinding(database, 4, repositoryId: 1, Severity.Medium, ScannerType.Secret);
                InsertFinding(database, 5, repositoryId: 1, Severity.Low, ScannerType.Package);
                InsertFinding(database, 6, repositoryId: 1, Severity.Low, ScannerType.Secret);

                HomeOverview overview = await Queries(database).ReadAsync(CancellationToken.None);

                RepositorySummary problemApp = overview.Repositories.Single(repository => repository.Id == 4);
                RepositorySummary victimRepo = overview.Repositories.Single(repository => repository.Id == 1);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That((problemApp.OpenCritical, problemApp.OpenHigh, problemApp.OpenMedium, problemApp.OpenLow), Is.EqualTo((1, 2, 0, 0)));
                    Assert.That((victimRepo.OpenCritical, victimRepo.OpenHigh, victimRepo.OpenMedium, victimRepo.OpenLow), Is.EqualTo((0, 0, 1, 2)));
                    Assert.That((overview.OpenSecrets, overview.OpenPackages, overview.OpenCodePatterns), Is.EqualTo((3, 2, 1)));
                }
            }
        }

        // Open as the Findings page counts it (Issue 5 design, decision 9; Issue 6 design, decision 4)
        [Test]
        public async Task ReadAsync_CountsAnExpiredFalsePositive_NotACurrentOneOrAResolvedOne()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertFalsePositive(database, 1, repositoryId: 4, Severity.Critical, ScannerType.Secret, until: Now.AddDays(-1));
                InsertFalsePositive(database, 2, repositoryId: 4, Severity.Critical, ScannerType.Secret, until: Now.AddDays(1));
                InsertFalsePositive(database, 3, repositoryId: 4, Severity.Critical, ScannerType.Secret, until: null);
                InsertFinding(database, 4, repositoryId: 4, Severity.High, ScannerType.Package, FindingStatus.Resolved);

                HomeOverview overview = await Queries(database).ReadAsync(CancellationToken.None);

                RepositorySummary problemApp = overview.Repositories.Single(repository => repository.Id == 4);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That((problemApp.OpenCritical, problemApp.OpenHigh), Is.EqualTo((1, 0)));
                    Assert.That((overview.OpenSecrets, overview.OpenPackages, overview.OpenCodePatterns), Is.EqualTo((1, 0, 0)));
                }
            }
        }

        // One grouped count, so the bars, the cards and the donut cannot disagree (decision 3)
        [Test]
        public async Task ReadAsync_TypeTotalsEqualSeverityTotals()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                Severity[] severities = Enum.GetValues<Severity>();
                ScannerType[] types = Enum.GetValues<ScannerType>();
                for (int id = 1; id <= 23; id++)
                {
                    InsertFinding(database, id, repositoryId: 1 + (id % 6), severities[id % severities.Length], types[id % types.Length]);
                }

                HomeOverview overview = await Queries(database).ReadAsync(CancellationToken.None);

                int bySeverity = overview.Repositories.Sum(repository => repository.OpenCritical + repository.OpenHigh + repository.OpenMedium + repository.OpenLow);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(bySeverity, Is.EqualTo(23));
                    Assert.That(overview.OpenSecrets + overview.OpenPackages + overview.OpenCodePatterns, Is.EqualTo(bySeverity));
                }
            }
        }

        private static HomeQueries Queries(SqliteTestDatabase database)
        {
            return new HomeQueries(database.CreateFactory(), new FakeTimeProvider(Now));
        }

        private static void InsertRepositories(SqliteTestDatabase database, IEnumerable<Repository> rows)
        {
            foreach (Repository row in rows)
            {
                // Written as RepoScanner writes them; EF Core keeps a Guid on SQLite as upper-case text
                database.Execute(string.Format(CultureInfo.InvariantCulture,
                    "INSERT INTO Repositories (Id, AzureDevOpsId, ProjectName, Name, DefaultBranch) VALUES ({0}, '{1}', '{2}', '{3}', '{4}')",
                    row.Id, row.AzureDevOpsId.ToString().ToUpperInvariant(), row.ProjectName, row.Name, row.DefaultBranch));
            }
        }

        private static void InsertScanRun(SqliteTestDatabase database, int id, int repositoryId, string status, string startedUtc)
        {
            database.Execute(string.Format(CultureInfo.InvariantCulture,
                "INSERT INTO ScanRuns (Id, RepositoryId, Status, StartedUtc) VALUES ({0}, {1}, '{2}', '{3}')",
                id, repositoryId, status, startedUtc));
        }

        private static void InsertFinding(SqliteTestDatabase database, int id, int repositoryId, Severity severity, ScannerType type, FindingStatus status = FindingStatus.Open)
        {
            Finding finding = SampleFindings.Make(id, repositoryId, severity, status);
            finding.ScannerType = type;
            SampleFindings.Insert(database, finding);
        }

        // A false positive until the given time, or for good with no time, with the reason the database insists on (Issue 5
        // design, decision 7)
        private static void InsertFalsePositive(SqliteTestDatabase database, int id, int repositoryId, Severity severity, ScannerType type, DateTime? until)
        {
            Finding finding = SampleFindings.Make(id, repositoryId, severity, FindingStatus.Suppressed);
            finding.ScannerType = type;
            finding.SuppressedUntilUtc = until;
            finding.SuppressionReason = "Only runs against the test database";
            SampleFindings.Insert(database, finding);
        }
    }
}
