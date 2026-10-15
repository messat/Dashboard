using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Data;
using NUnit.Framework;

namespace Dashboard.Tests.Data
{
    // The Scan activity page's read on SQLite: a page of scan runs with their repositories, filtered, ordered and paged
    // in SQL, and the repositories for the select (Issue 4 design, decisions 2, 9 and 13)
    [TestFixture]
    public class ScanRunQueriesTests
    {
        private static readonly ScanRunStatus[] NoStatuses = Array.Empty<ScanRunStatus>();

        [Test]
        public async Task ListAsync_ComesNewestFirst()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertScanRun(database, 1, repositoryId: 4, "Completed", "2026-10-14 02:00:00");
                InsertScanRun(database, 2, repositoryId: 4, "Failed", "2026-10-14 05:00:00");
                // The highest Id, started earliest, as a run whose row was written late would be
                InsertScanRun(database, 3, repositoryId: 4, "Completed", "2026-10-13 02:00:00");

                ScanRunPage page = await new ScanRunQueries(database.CreateFactory()).ListAsync(ScanRunFilter.All, 0, 50, CancellationToken.None);

                Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 2, 1, 3 }));
            }
        }

        // The tie-break stops rows swapping places between re-reads (decision 2)
        [Test]
        public async Task ListAsync_OnATieInStartTime_PutsTheHigherIdFirst()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertScanRun(database, 20, repositoryId: 4, "Failed", "2026-10-14 05:00:00");
                InsertScanRun(database, 21, repositoryId: 4, "Completed", "2026-10-14 05:00:00");
                InsertScanRun(database, 19, repositoryId: 4, "Completed", "2026-10-14 05:00:00");

                ScanRunPage page = await new ScanRunQueries(database.CreateFactory()).ListAsync(ScanRunFilter.All, 0, 50, CancellationToken.None);

                Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 21, 20, 19 }));
            }
        }

        // Each row carries the repository the page draws and the tooltip's Azure DevOps ID (decisions 4 and 9)
        [Test]
        public async Task ListAsync_GivesEachRowItsRepository()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertScanRun(database, 1, repositoryId: 6, "Completed", "2026-10-14 05:00:00");

                ScanRunPage page = await new ScanRunQueries(database.CreateFactory()).ListAsync(ScanRunFilter.All, 0, 50, CancellationToken.None);

                ScanRunRow row = page.Rows.Single();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(row.Id, Is.EqualTo(1));
                    Assert.That(row.RepositoryId, Is.EqualTo(6));
                    Assert.That(row.AzureDevOpsId, Is.EqualTo(Guid.Parse("36c582af-93e3-1074-ddb1-59e2d924a496")));
                    Assert.That(row.ProjectName, Is.EqualTo("Kudos Wall"));
                    Assert.That(row.RepositoryName, Is.EqualTo("victim-repo"));
                    Assert.That(row.Status, Is.EqualTo(ScanRunStatus.Completed));
                    Assert.That(row.StartedUtc, Is.EqualTo(new DateTime(2026, 10, 14, 5, 0, 0)));
                }
            }
        }

        // A Running run has no CompletedUtc, so its Duration is not drawn (decision 7)
        [Test]
        public async Task ListAsync_ReadsCompletedUtc()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertScanRun(database, 1, repositoryId: 4, "Completed", "2026-10-14 05:00:00", "2026-10-14 05:00:03");
                InsertScanRun(database, 2, repositoryId: 4, "Running", "2026-10-14 06:00:00");

                ScanRunPage page = await new ScanRunQueries(database.CreateFactory()).ListAsync(ScanRunFilter.All, 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Rows.Single(row => row.Id == 1).CompletedUtc, Is.EqualTo(new DateTime(2026, 10, 14, 5, 0, 3)));
                    Assert.That(page.Rows.Single(row => row.Id == 2).CompletedUtc, Is.Null);
                }
            }
        }

        // By Repositories.Id, not by name: the two victim-repo rows in Kudos Wall are told apart by it (decision 11)
        [Test]
        public async Task ListAsync_FiltersByRepository()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertScanRun(database, 1, repositoryId: 1, "Completed", "2026-10-14 01:00:00");
                InsertScanRun(database, 2, repositoryId: 6, "Completed", "2026-10-14 02:00:00");
                InsertScanRun(database, 3, repositoryId: 4, "Completed", "2026-10-14 03:00:00");
                InsertScanRun(database, 4, repositoryId: 6, "Failed", "2026-10-14 04:00:00");

                ScanRunPage page = await new ScanRunQueries(database.CreateFactory()).ListAsync(new ScanRunFilter(6, NoStatuses), 0, 50, CancellationToken.None);

                Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 4, 2 }));
            }
        }

        [Test]
        public async Task ListAsync_FiltersByOneStatus()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertOneRunOfEachStatus(database);

                ScanRunPage page = await new ScanRunQueries(database.CreateFactory()).ListAsync(new ScanRunFilter(null, new[] { ScanRunStatus.Failed }), 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 4 }));
                    Assert.That(page.Rows.Select(row => row.Status), Is.All.EqualTo(ScanRunStatus.Failed));
                }
            }
        }

        // Any of the pressed chips' statuses, not all of them (decision 10)
        [Test]
        public async Task ListAsync_FiltersBySeveralStatuses()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertOneRunOfEachStatus(database);

                ScanRunPage page = await new ScanRunQueries(database.CreateFactory()).ListAsync(new ScanRunFilter(null, new[] { ScanRunStatus.Failed, ScanRunStatus.Running }), 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 4, 1 }));
                    Assert.That(page.Rows.Select(row => row.Status), Is.EqualTo(new[] { ScanRunStatus.Failed, ScanRunStatus.Running }));
                }
            }
        }

        // None pressed shows every status (decision 10)
        [Test]
        public async Task ListAsync_WithNoStatuses_GivesEveryStatus()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertOneRunOfEachStatus(database);

                ScanRunPage page = await new ScanRunQueries(database.CreateFactory()).ListAsync(new ScanRunFilter(null, NoStatuses), 0, 50, CancellationToken.None);

                Assert.That(page.Rows.Select(row => row.Status), Is.EqualTo(new[] { ScanRunStatus.Failed, ScanRunStatus.PartiallyCompleted, ScanRunStatus.Completed, ScanRunStatus.Running }));
            }
        }

        [Test]
        public async Task ListAsync_FiltersByRepositoryAndStatusTogether()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertScanRun(database, 1, repositoryId: 4, "Failed", "2026-10-14 01:00:00");
                InsertScanRun(database, 2, repositoryId: 4, "Completed", "2026-10-14 02:00:00");
                InsertScanRun(database, 3, repositoryId: 1, "Failed", "2026-10-14 03:00:00");
                InsertScanRun(database, 4, repositoryId: 4, "Running", "2026-10-14 04:00:00");

                ScanRunPage page = await new ScanRunQueries(database.CreateFactory()).ListAsync(new ScanRunFilter(4, new[] { ScanRunStatus.Failed, ScanRunStatus.Running }), 0, 50, CancellationToken.None);

                Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 4, 1 }));
            }
        }

        // The page reads only its own rows (decision 13): five skipped of seven leaves the two oldest, and a take stops short
        [Test]
        public async Task ListAsync_SkipsAndTakes()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertSevenRuns(database);
                ScanRunQueries queries = new ScanRunQueries(database.CreateFactory());

                ScanRunPage lastPage = await queries.ListAsync(ScanRunFilter.All, 5, 50, CancellationToken.None);
                ScanRunPage middle = await queries.ListAsync(ScanRunFilter.All, 2, 3, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(lastPage.Rows.Select(row => row.Id), Is.EqualTo(new[] { 2, 1 }));
                    Assert.That(middle.Rows.Select(row => row.Id), Is.EqualTo(new[] { 5, 4, 3 }));
                }
            }
        }

        // MatchingCount is what the page's paginator and "2 of 7 scan runs" count, TotalCount the "of 7" (decision 12)
        [Test]
        public async Task ListAsync_CountsMatchingAndTotal()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertSevenRuns(database);
                ScanRunQueries queries = new ScanRunQueries(database.CreateFactory());

                ScanRunPage filtered = await queries.ListAsync(new ScanRunFilter(null, new[] { ScanRunStatus.Failed }), 0, 50, CancellationToken.None);
                ScanRunPage everything = await queries.ListAsync(ScanRunFilter.All, 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(filtered.MatchingCount, Is.EqualTo(2));
                    Assert.That(filtered.TotalCount, Is.EqualTo(7));
                    Assert.That(everything.MatchingCount, Is.EqualTo(7));
                    Assert.That(everything.TotalCount, Is.EqualTo(7));
                }
            }
        }

        // The counts cover every match, not only the page taken
        [Test]
        public async Task ListAsync_CountsRunsBeyondThePageTaken()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                InsertSevenRuns(database);

                ScanRunPage page = await new ScanRunQueries(database.CreateFactory()).ListAsync(ScanRunFilter.All, 0, 3, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Rows, Has.Count.EqualTo(3));
                    Assert.That(page.MatchingCount, Is.EqualTo(7));
                    Assert.That(page.TotalCount, Is.EqualTo(7));
                }
            }
        }

        [Test]
        public async Task ListAsync_WithNoRuns_GivesAnEmptyPage()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);

                ScanRunPage page = await new ScanRunQueries(database.CreateFactory()).ListAsync(ScanRunFilter.All, 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Rows, Is.Empty);
                    Assert.That(page.MatchingCount, Is.Zero);
                    Assert.That(page.TotalCount, Is.Zero);
                }
            }
        }

        // A negative skip or a take below one is a bug in the page, not an empty page (decision 13)
        [TestCase(-1, 50)]
        [TestCase(0, 0)]
        public void ListAsync_WithANegativeSkipOrNoTake_Throws(int skip, int take)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                ScanRunQueries queries = new ScanRunQueries(database.CreateFactory());

                Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => queries.ListAsync(ScanRunFilter.All, skip, take, CancellationToken.None));
            }
        }

        // Every repository for the select, with or without runs, as Repositories sorts them: by name, then project, then
        // Azure DevOps ID, so options never swap places between re-reads (decisions 9 and 10)
        [Test]
        public async Task ListRepositoriesAsync_GivesEveryRepositoryInOrder()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database, SampleRepositories.Rows);
                // Only repository 1 has a run, so most of the six have none
                InsertScanRun(database, 1, repositoryId: 1, "Completed", "2026-10-14 05:00:00");

                IReadOnlyList<RepositoryOption> options = await new ScanRunQueries(database.CreateFactory()).ListRepositoriesAsync(CancellationToken.None);

                RepositoryOption first = options[0];
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(options.Select(option => option.Id), Is.EqualTo(new[] { 5, 3, 2, 4, 6, 1 }));
                    Assert.That(first.Name, Is.EqualTo("DynamicsWorkbench"));
                    Assert.That(first.ProjectName, Is.EqualTo("Kudos Wall"));
                    Assert.That(first.AzureDevOpsId, Is.EqualTo(Guid.Parse("571382eb-bcf9-4905-a249-d3d382215550")));
                }
            }
        }

        // One run of each status, ids 1 to 4 in time order: id 1 is Running and the oldest, id 4 is Failed and the newest
        private static void InsertOneRunOfEachStatus(SqliteTestDatabase database)
        {
            InsertScanRun(database, 1, repositoryId: 4, "Running", "2026-10-14 01:00:00");
            InsertScanRun(database, 2, repositoryId: 4, "Completed", "2026-10-14 02:00:00", "2026-10-14 02:00:03");
            InsertScanRun(database, 3, repositoryId: 4, "PartiallyCompleted", "2026-10-14 03:00:00", "2026-10-14 03:00:05");
            InsertScanRun(database, 4, repositoryId: 4, "Failed", "2026-10-14 04:00:00", "2026-10-14 04:00:01");
        }

        // Seven runs, ids 1 to 7, newest last in time, two of them Failed (ids 2 and 6) and the rest Completed
        private static void InsertSevenRuns(SqliteTestDatabase database)
        {
            for (int id = 1; id <= 7; id++)
            {
                string status = id == 2 || id == 6 ? "Failed" : "Completed";
                InsertScanRun(database, id, repositoryId: 4, status, string.Format(CultureInfo.InvariantCulture, "2026-10-14 0{0}:00:00", id));
            }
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

        // A run with no CompletedUtc is stored as NULL, as RepoScanner stores a Running run
        private static void InsertScanRun(SqliteTestDatabase database, int id, int repositoryId, string status, string startedUtc, string? completedUtc = null)
        {
            string completed = completedUtc is null ? "NULL" : "'" + completedUtc + "'";
            database.Execute(string.Format(CultureInfo.InvariantCulture,
                "INSERT INTO ScanRuns (Id, RepositoryId, Status, StartedUtc, CompletedUtc) VALUES ({0}, {1}, '{2}', '{3}', {4})",
                id, repositoryId, status, startedUtc, completed));
        }
    }
}
