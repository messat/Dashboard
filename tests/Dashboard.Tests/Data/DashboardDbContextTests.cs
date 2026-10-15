using System;
using System.Linq;
using Dashboard.Data;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace Dashboard.Tests.Data
{
    // The dashboard's own copy of RepoScanner's Repositories and ScanRuns (DASH-ADR-001): the columns it reads, with
    // the status stored as text as RepoScanner stores it (Issue 1 design, decision 7)
    [TestFixture]
    public class DashboardDbContextTests
    {
        [Test]
        public void ScanRun_ReadsBackWithItsStatusStoredAsText()
        {
            Guid azureDevOpsId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
            DateTime startedUtc = new DateTime(2026, 10, 11, 15, 31, 0, DateTimeKind.Utc);

            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                // Arranged through the model here; the app itself never saves (Issue 1 design, decision 8)
                using (DashboardDbContext context = new DashboardDbContext(database.Options))
                {
                    Repository repository = new Repository { AzureDevOpsId = azureDevOpsId, ProjectName = "Kudos Wall", Name = "victim-repo", DefaultBranch = "main" };
                    context.Repositories.Add(repository);
                    context.SaveChanges();
                    context.ScanRuns.Add(new ScanRun { RepositoryId = repository.Id, Status = ScanRunStatus.Running, StartedUtc = startedUtc });
                    context.SaveChanges();
                }

                using (DashboardDbContext context = new DashboardDbContext(database.Options))
                {
                    Repository repository = context.Repositories.Single();
                    ScanRun scanRun = context.ScanRuns.Single();

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(repository.AzureDevOpsId, Is.EqualTo(azureDevOpsId));
                        Assert.That(repository.ProjectName, Is.EqualTo("Kudos Wall"));
                        Assert.That(repository.Name, Is.EqualTo("victim-repo"));
                        Assert.That(repository.DefaultBranch, Is.EqualTo("main"));
                        Assert.That(scanRun.RepositoryId, Is.EqualTo(repository.Id));
                        Assert.That(scanRun.Status, Is.EqualTo(ScanRunStatus.Running));
                        Assert.That(scanRun.StartedUtc, Is.EqualTo(startedUtc));
                        Assert.That(database.Scalar("SELECT Status FROM ScanRuns"), Is.EqualTo("Running"));
                    }
                }
            }
        }

        // CompletedUtc is read as it is stored: a time for a finished run, null for a Running one (Issue 4 design, decisions 7 and 8)
        [Test]
        public void ScanRuns_ReadCompletedUtc()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                database.Execute("INSERT INTO Repositories (Id, AzureDevOpsId, ProjectName, Name, DefaultBranch) VALUES (4, 'A10AAA4B-2A48-403E-81DD-8724F07B3F85', 'Kudos Wall', 'ProblemApp', 'main')");
                database.Execute("INSERT INTO ScanRuns (Id, RepositoryId, Status, StartedUtc, CompletedUtc) VALUES (1, 4, 'Completed', '2026-10-14 05:00:00', '2026-10-14 05:00:03')");
                database.Execute("INSERT INTO ScanRuns (Id, RepositoryId, Status, StartedUtc, CompletedUtc) VALUES (2, 4, 'Running', '2026-10-14 06:00:00', NULL)");

                using (DashboardDbContext context = new DashboardDbContext(database.Options))
                {
                    ScanRun completed = context.ScanRuns.Single(scanRun => scanRun.Id == 1);
                    ScanRun running = context.ScanRuns.Single(scanRun => scanRun.Id == 2);

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(completed.CompletedUtc, Is.EqualTo(new DateTime(2026, 10, 14, 5, 0, 3)));
                        Assert.That(running.CompletedUtc, Is.Null);
                    }
                }
            }
        }

        // RepoScanner's ScanRunConfiguration maps CompletedUtc as an optional column, so the model must too: a required one
        // would make every Running run unreadable (Issue 4 design, decision 8)
        [Test]
        public void Model_MapsCompletedUtcAsOptional()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                using (DashboardDbContext context = new DashboardDbContext(database.Options))
                {
                    IProperty? completedUtc = context.Model.FindEntityType(typeof(ScanRun))?.FindProperty(nameof(ScanRun.CompletedUtc));

                    Assert.That(completedUtc?.IsNullable, Is.True);
                }
            }
        }

        // The Findings copy, for the Repositories page's open counts: severity and status stored as their names, as
        // RepoScanner stores them (Issue 3 design, decision 24)
        [Test]
        public void Finding_ReadsSeverityAndStatusStoredAsText()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                database.Execute("INSERT INTO Repositories (Id, AzureDevOpsId, ProjectName, Name, DefaultBranch) VALUES (4, 'A10AAA4B-2A48-403E-81DD-8724F07B3F85', 'Kudos Wall', 'ProblemApp', 'main')");
                database.Execute("INSERT INTO Findings (Id, RepositoryId, Severity, Status) VALUES (1, 4, 'Critical', 'Suppressed')");

                using (DashboardDbContext context = new DashboardDbContext(database.Options))
                {
                    Finding finding = context.Findings.Single();

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(finding.Id, Is.EqualTo(1));
                        Assert.That(finding.RepositoryId, Is.EqualTo(4));
                        Assert.That(finding.Severity, Is.EqualTo(Severity.Critical));
                        Assert.That(finding.Status, Is.EqualTo(FindingStatus.Suppressed));
                    }
                }
            }
        }
    }
}
