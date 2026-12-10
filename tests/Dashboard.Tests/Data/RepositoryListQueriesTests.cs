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
    // The Repositories page's read on SQLite: one summary per repository, its latest scan run and its open findings per
    // severity, the open ones by the Issue 5 design's decision 10 (Issue 3 design, decisions 7, 8, 13 and 23)
    [TestFixture]
    public class RepositoryListQueriesTests
    {
        // The clock the open count reads: a false positive is judged against it (Issue 5 design, decision 9)
        private static readonly DateTime Now = new DateTime(2026, 10, 15, 12, 0, 0, DateTimeKind.Utc);

        [Test]
        public async Task ListAsync_GivesOneSummaryPerRepository()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);

                IReadOnlyList<RepositorySummary> summaries = await Queries(database).ListAsync(CancellationToken.None);

                RepositorySummary problemApp = summaries.Single(summary => summary.Id == 4);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(summaries.Select(summary => summary.Id), Is.EquivalentTo(new[] { 1, 2, 3, 4, 5, 6 }));
                    Assert.That(problemApp.AzureDevOpsId, Is.EqualTo(Guid.Parse("a10aaa4b-2a48-403e-81dd-8724f07b3f85")));
                    Assert.That(problemApp.ProjectName, Is.EqualTo("Kudos Wall"));
                    Assert.That(problemApp.Name, Is.EqualTo("ProblemApp"));
                    Assert.That(problemApp.DefaultBranch, Is.EqualTo("main"));
                }
            }
        }

        [Test]
        public async Task ListAsync_WithNoRepositories_GivesNone()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                IReadOnlyList<RepositorySummary> summaries = await Queries(database).ListAsync(CancellationToken.None);

                Assert.That(summaries, Is.Empty);
            }
        }

        // The run with the newest start, whatever its Id or trigger (decision 8)
        [Test]
        public async Task ListAsync_TakesTheLatestRunByStartTime()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertScanRun(database, 10, repositoryId: 4, "Completed", "2026-10-14 02:00:00");
                InsertScanRun(database, 11, repositoryId: 4, "Failed", "2026-10-14 05:00:00");
                // A higher Id that started earlier, as a run whose row was written late would
                InsertScanRun(database, 12, repositoryId: 4, "PartiallyCompleted", "2026-10-13 02:00:00");
                InsertScanRun(database, 13, repositoryId: 1, "Running", "2026-10-14 11:29:00");

                IReadOnlyList<RepositorySummary> summaries = await Queries(database).ListAsync(CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(summaries.Single(summary => summary.Id == 4).LatestScan, Is.EqualTo(new LatestScan(11, ScanRunStatus.Failed, new DateTime(2026, 10, 14, 5, 0, 0))));
                    Assert.That(summaries.Single(summary => summary.Id == 1).LatestScan, Is.EqualTo(new LatestScan(13, ScanRunStatus.Running, new DateTime(2026, 10, 14, 11, 29, 0))));
                }
            }
        }

        [Test]
        public async Task ListAsync_OnATieInStartTime_TakesTheHigherId()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertScanRun(database, 21, repositoryId: 4, "Completed", "2026-10-14 05:00:00");
                InsertScanRun(database, 20, repositoryId: 4, "Failed", "2026-10-14 05:00:00");

                IReadOnlyList<RepositorySummary> summaries = await Queries(database).ListAsync(CancellationToken.None);

                Assert.That(summaries.Single(summary => summary.Id == 4).LatestScan?.Id, Is.EqualTo(21));
            }
        }

        [Test]
        public async Task ListAsync_WithNoRuns_GivesNoLatestScan()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertScanRun(database, 1, repositoryId: 1, "Completed", "2026-10-14 05:00:00");

                IReadOnlyList<RepositorySummary> summaries = await Queries(database).ListAsync(CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(summaries.Single(summary => summary.Id == 1).LatestScan, Is.Not.Null);
                    Assert.That(summaries.Single(summary => summary.Id == 4).LatestScan, Is.Null);
                }
            }
        }

        // Only Open counts: Resolved and Suppressed are the scanner's to change, and are not counted (decision 7)
        [Test]
        public async Task ListAsync_CountsOpenFindingsPerSeverity()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertFinding(database, 1, repositoryId: 4, Severity.Critical, FindingStatus.Open);
                InsertFinding(database, 2, repositoryId: 4, Severity.Critical, FindingStatus.Open);
                InsertFinding(database, 3, repositoryId: 4, Severity.High, FindingStatus.Open);
                InsertFinding(database, 4, repositoryId: 4, Severity.Critical, FindingStatus.Resolved);
                InsertFinding(database, 5, repositoryId: 4, Severity.High, FindingStatus.Suppressed);
                InsertFinding(database, 6, repositoryId: 1, Severity.Low, FindingStatus.Open);

                IReadOnlyList<RepositorySummary> summaries = await Queries(database).ListAsync(CancellationToken.None);

                RepositorySummary problemApp = summaries.Single(summary => summary.Id == 4);
                RepositorySummary victimRepo = summaries.Single(summary => summary.Id == 1);
                RepositorySummary kudosWall = summaries.Single(summary => summary.Id == 3);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(new[] { problemApp.OpenCritical, problemApp.OpenHigh, problemApp.OpenMedium, problemApp.OpenLow }, Is.EqualTo(new[] { 2, 1, 0, 0 }));
                    Assert.That(new[] { victimRepo.OpenCritical, victimRepo.OpenHigh, victimRepo.OpenMedium, victimRepo.OpenLow }, Is.EqualTo(new[] { 0, 0, 0, 1 }));
                    Assert.That(new[] { kudosWall.OpenCritical, kudosWall.OpenHigh, kudosWall.OpenMedium, kudosWall.OpenLow }, Is.EqualTo(new[] { 0, 0, 0, 0 }));
                }
            }
        }

        // An expired false positive counts as open, since the database says Suppressed until the next scan reopens it, and
        // the Findings page the row opens lists it as Open. A current one, and a permanent one, are not counted (Issue 5
        // design, decisions 9 and 10; RepoScanner ADR-019).
        [Test]
        public async Task ListAsync_CountsAnExpiredFalsePositiveAsOpen()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertFinding(database, 1, repositoryId: 4, Severity.Critical, FindingStatus.Open);
                InsertFalsePositive(database, 2, repositoryId: 4, Severity.Critical, until: Now.AddDays(-1));
                // Until exactly now is expired too, as the Findings page lists it
                InsertFalsePositive(database, 3, repositoryId: 4, Severity.High, until: Now);
                // Current: until tomorrow, and until no date at all
                InsertFalsePositive(database, 4, repositoryId: 4, Severity.Critical, until: Now.AddDays(1));
                InsertFalsePositive(database, 5, repositoryId: 4, Severity.Medium, until: null);

                IReadOnlyList<RepositorySummary> summaries = await Queries(database).ListAsync(CancellationToken.None);

                RepositorySummary problemApp = summaries.Single(summary => summary.Id == 4);
                Assert.That(new[] { problemApp.OpenCritical, problemApp.OpenHigh, problemApp.OpenMedium, problemApp.OpenLow }, Is.EqualTo(new[] { 2, 1, 0, 0 }));
            }
        }

        // The count follows the clock, not the database: the same rows count one more once the clock passes the date
        [Test]
        public async Task ListAsync_CountsAFalsePositiveOnceTheClockPassesItsDate()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertFalsePositive(database, 1, repositoryId: 4, Severity.High, until: Now.AddDays(1));
                FakeTimeProvider clock = new FakeTimeProvider(new DateTimeOffset(Now));
                RepositoryListQueries queries = new RepositoryListQueries(database.CreateFactory(), clock);

                IReadOnlyList<RepositorySummary> before = await queries.ListAsync(CancellationToken.None);
                clock.SetUtcNow(new DateTimeOffset(Now.AddDays(1)));
                IReadOnlyList<RepositorySummary> after = await queries.ListAsync(CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(before.Single(summary => summary.Id == 4).OpenHigh, Is.Zero);
                    Assert.That(after.Single(summary => summary.Id == 4).OpenHigh, Is.EqualTo(1));
                }
            }
        }

        // Rows never swap places between re-reads: the two victim-repo rows in Kudos Wall come by Azure DevOps ID (decision 13)
        [Test]
        public async Task ListAsync_SortsByNameThenProjectThenAzureDevOpsId()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertRepository(database, new Repository { Id = 7, AzureDevOpsId = Guid.Parse("00000000-0000-0000-0000-000000000007"), ProjectName = "Agile", Name = "Victim-Repo", DefaultBranch = "main" });

                IReadOnlyList<RepositorySummary> summaries = await Queries(database).ListAsync(CancellationToken.None);

                Assert.That(summaries.Select(summary => summary.Id), Is.EqualTo(new[] { 5, 3, 2, 4, 7, 6, 1 }));
            }
        }

        // A row from a scan of a local folder, which has no Scan now button (decision 9a)
        [Test]
        public async Task ListAsync_MarksLocalRows()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepository(database, SampleRepositories.WithId(1));
                InsertRepository(database, new Repository { Id = 7, AzureDevOpsId = Guid.Parse("5a0c6b1e-0000-4000-8000-000000000007"), ProjectName = "Local", Name = "Dashboard", DefaultBranch = "local" });

                IReadOnlyList<RepositorySummary> summaries = await Queries(database).ListAsync(CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(summaries.Single(summary => summary.Id == 7).IsLocal, Is.True);
                    Assert.That(summaries.Single(summary => summary.Id == 1).IsLocal, Is.False);
                }
            }
        }

        // The row Scan now builds its message from, read at the moment of the click (decision 18)
        [Test]
        public async Task GetAsync_GivesTheRow()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);

                Repository? repository = await Queries(database).GetAsync(6, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(repository?.Id, Is.EqualTo(6));
                    Assert.That(repository?.AzureDevOpsId, Is.EqualTo(Guid.Parse("36c582af-93e3-1074-ddb1-59e2d924a496")));
                    Assert.That(repository?.ProjectName, Is.EqualTo("Kudos Wall"));
                    Assert.That(repository?.Name, Is.EqualTo("victim-repo"));
                    Assert.That(repository?.DefaultBranch, Is.EqualTo("main"));
                }
            }
        }

        [Test]
        public async Task GetAsync_WhenTheRowIsGone_GivesNull()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);

                Repository? repository = await Queries(database).GetAsync(99, CancellationToken.None);

                Assert.That(repository, Is.Null);
            }
        }

        // Reads at the fixed clock, so what counts as open does not depend on the day the test runs
        private static RepositoryListQueries Queries(SqliteTestDatabase database)
        {
            return new RepositoryListQueries(database.CreateFactory(), new FakeTimeProvider(new DateTimeOffset(Now)));
        }

        private static void InsertRepositories(SqliteTestDatabase database, IEnumerable<Repository> rows)
        {
            foreach (Repository row in rows)
            {
                InsertRepository(database, row);
            }
        }

        // Written as RepoScanner writes them: the app itself never saves (Issue 1 design, decision 8). EF Core keeps a
        // Guid on SQLite as upper-case text.
        private static void InsertRepository(SqliteTestDatabase database, Repository row)
        {
            database.Execute(string.Format(CultureInfo.InvariantCulture,
                "INSERT INTO Repositories (Id, AzureDevOpsId, ProjectName, Name, DefaultBranch) VALUES ({0}, '{1}', '{2}', '{3}', '{4}')",
                row.Id, row.AzureDevOpsId.ToString().ToUpperInvariant(), row.ProjectName, row.Name, row.DefaultBranch));
        }

        private static void InsertScanRun(SqliteTestDatabase database, int id, int repositoryId, string status, string startedUtc)
        {
            database.Execute(string.Format(CultureInfo.InvariantCulture,
                "INSERT INTO ScanRuns (Id, RepositoryId, Status, StartedUtc) VALUES ({0}, {1}, '{2}', '{3}')",
                id, repositoryId, status, startedUtc));
        }

        // A false positive until the given time, or for good with no time, with the reason the database insists on (Issue 5
        // design, decision 7)
        private static void InsertFalsePositive(SqliteTestDatabase database, int id, int repositoryId, Severity severity, DateTime? until)
        {
            Finding finding = SampleFindings.Make(id, repositoryId, severity, FindingStatus.Suppressed);
            finding.SuppressedUntilUtc = until;
            finding.SuppressionReason = "Only runs against the test database";
            SampleFindings.Insert(database, finding);
        }

        // A Suppressed finding is given the reason the database insists on (Issue 5 design, decision 7)
        private static void InsertFinding(SqliteTestDatabase database, int id, int repositoryId, Severity severity, FindingStatus status)
        {
            Finding finding = SampleFindings.Make(id, repositoryId, severity, status);
            if (status == FindingStatus.Suppressed)
            {
                finding.SuppressionReason = "Only runs against the test database";
            }

            SampleFindings.Insert(database, finding);
        }
    }
}
