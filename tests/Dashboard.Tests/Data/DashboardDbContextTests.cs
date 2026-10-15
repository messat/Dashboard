using System;
using System.Linq;
using Dashboard.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace Dashboard.Tests.Data
{
    // The dashboard's own copy of RepoScanner's Repositories, ScanRuns, Findings and FindingEvents (DASH-ADR-001): the
    // columns it reads, with each enum stored as text as RepoScanner stores it (Issue 1 design, decision 7; Issue 5
    // design, decisions 5 to 7)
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
                Finding suppressed = SampleFindings.Make(1, 4, Severity.Critical, FindingStatus.Suppressed);
                suppressed.SuppressionReason = "Only runs against the test database";
                SampleFindings.Insert(database, suppressed);

                using (DashboardDbContext context = new DashboardDbContext(database.Options))
                {
                    Finding finding = context.Findings.Single();

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(finding.Id, Is.EqualTo(1));
                        Assert.That(finding.RepositoryId, Is.EqualTo(4));
                        Assert.That(finding.Severity, Is.EqualTo(Severity.Critical));
                        Assert.That(finding.Status, Is.EqualTo(FindingStatus.Suppressed));
                        Assert.That(database.Scalar("SELECT Severity FROM Findings"), Is.EqualTo("Critical"));
                        Assert.That(database.Scalar("SELECT Status FROM Findings"), Is.EqualTo("Suppressed"));
                    }
                }
            }
        }

        // A secret, a package and a code-pattern finding, each written with every column it uses and read back whole, with the
        // scanner's type stored as its name (Issue 5 design, decisions 5 and 6)
        [Test]
        public void Findings_ReadEveryMappedColumn()
        {
            Finding secret = SampleFindings.Make(1, 4, Severity.Critical);
            secret.ScannerType = ScannerType.Secret;
            secret.RuleId = "SEC001";
            secret.FilePath = "deploy/keys/signing.pem";
            secret.LineNumber = 1;
            secret.Message = "Private key";
            secret.MaskedPreview = "MIIE****";

            Finding package = SampleFindings.Make(2, 4, Severity.Medium, FindingStatus.Resolved);
            package.ScannerType = ScannerType.Package;
            package.RuleId = "PKG001";
            package.FilePath = "src/App/App.csproj";
            package.LineNumber = null;
            package.Message = "System.Text.Json 8.0.3 has a known vulnerability";
            package.PackageName = "System.Text.Json";
            package.PackageVersion = "8.0.3";
            package.AdvisoryUrl = "https://github.com/advisories/GHSA-hh2w-p6rv-4g7w";
            package.LastSeenUtc = new DateTime(2026, 10, 13, 2, 0, 5, DateTimeKind.Utc);
            package.ResolvedUtc = new DateTime(2026, 10, 14, 9, 30, 0, DateTimeKind.Utc);

            Finding codePattern = SampleFindings.Make(3, 4, Severity.Low, FindingStatus.Suppressed);
            codePattern.SuppressedUntilUtc = new DateTime(2026, 11, 12, 0, 0, 0, DateTimeKind.Utc);
            codePattern.SuppressedBy = "CONTOSO\\muham";
            codePattern.SuppressionReason = "Only runs against the test database";

            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, secret, package, codePattern);

                using (DashboardDbContext context = new DashboardDbContext(database.Options))
                {
                    using (Assert.EnterMultipleScope())
                    {
                        // Every property of each finding, so a column the model forgot reads back empty and fails here
                        Assert.That(context.Findings.Single(finding => finding.Id == 1), Is.EqualTo(secret).UsingPropertiesComparer());
                        Assert.That(context.Findings.Single(finding => finding.Id == 2), Is.EqualTo(package).UsingPropertiesComparer());
                        Assert.That(context.Findings.Single(finding => finding.Id == 3), Is.EqualTo(codePattern).UsingPropertiesComparer());
                        Assert.That(database.Scalar("SELECT ScannerType FROM Findings WHERE Id = 1"), Is.EqualTo("Secret"));
                        Assert.That(database.Scalar("SELECT ScannerType FROM Findings WHERE Id = 2"), Is.EqualTo("Package"));
                        Assert.That(database.Scalar("SELECT ScannerType FROM Findings WHERE Id = 3"), Is.EqualTo("CodePattern"));
                    }
                }
            }
        }

        // Each Findings column as RepoScanner's FindingConfiguration maps it: length, Unicode and whether it may be empty. SQLite
        // ignores lengths, so the model is the only place they can be checked (Issue 5 design, decision 5).
        [TestCase(nameof(Finding.ScannerType), 20, false, false)]
        [TestCase(nameof(Finding.RuleId), 10, false, false)]
        [TestCase(nameof(Finding.Severity), 20, false, false)]
        [TestCase(nameof(Finding.FilePath), 1024, null, false)]
        [TestCase(nameof(Finding.LineNumber), null, null, true)]
        [TestCase(nameof(Finding.Message), 1000, null, false)]
        [TestCase(nameof(Finding.MaskedPreview), 200, null, true)]
        [TestCase(nameof(Finding.PackageName), 256, null, true)]
        [TestCase(nameof(Finding.PackageVersion), 64, null, true)]
        [TestCase(nameof(Finding.AdvisoryUrl), 2048, null, true)]
        [TestCase(nameof(Finding.Status), 20, false, false)]
        [TestCase(nameof(Finding.FirstSeenUtc), null, null, false)]
        [TestCase(nameof(Finding.LastSeenUtc), null, null, false)]
        [TestCase(nameof(Finding.ResolvedUtc), null, null, true)]
        [TestCase(nameof(Finding.SuppressedUntilUtc), null, null, true)]
        [TestCase(nameof(Finding.SuppressedBy), 256, null, true)]
        [TestCase(nameof(Finding.SuppressionReason), 1000, null, true)]
        public void Model_MapsFindingsColumnsAsRepoScanner(string column, int? maxLength, bool? isUnicode, bool isNullable)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                using (DashboardDbContext context = new DashboardDbContext(database.Options))
                {
                    IProperty? property = context.Model.FindEntityType(typeof(Finding))?.FindProperty(column);

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(property, Is.Not.Null);
                        Assert.That(property?.GetMaxLength(), Is.EqualTo(maxLength));
                        Assert.That(property?.IsUnicode(), Is.EqualTo(isUnicode));
                        Assert.That(property?.IsNullable, Is.EqualTo(isNullable));
                    }
                }
            }
        }

        // The scanner's fingerprint and the secret's hash are left out of the model, so no page can show either by mistake: an
        // unsalted SHA-256 of a short secret can be recovered by hashing guesses (Issue 5 design, decision 5; RepoScanner ADR-023)
        [Test]
        public void Model_DoesNotMapFingerprintOrSecretHash()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                using (DashboardDbContext context = new DashboardDbContext(database.Options))
                {
                    IEntityType? finding = context.Model.FindEntityType(typeof(Finding));

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(finding, Is.Not.Null);
                        Assert.That(finding?.FindProperty("Fingerprint"), Is.Null);
                        Assert.That(finding?.FindProperty("SecretHash"), Is.Null);
                        Assert.That(database.Scalar("SELECT COUNT(*) FROM pragma_table_info('Findings') WHERE name IN ('Fingerprint', 'SecretHash')"), Is.EqualTo(0L));
                    }
                }
            }
        }

        // An event the scanner added for a scan run, and one the dashboard added with none, each read back whole with its type
        // stored as its name (Issue 5 design, decision 6)
        [Test]
        public void FindingEvents_ReadEveryColumn()
        {
            FindingEvent detected = new FindingEvent
            {
                Id = 1,
                FindingId = 1,
                ScanRunId = 7,
                EventType = FindingEventType.Detected,
                OccurredUtc = new DateTime(2026, 10, 12, 2, 0, 3, DateTimeKind.Utc),
                Actor = "scanner",
                Detail = null
            };
            FindingEvent suppressed = new FindingEvent
            {
                Id = 2,
                FindingId = 1,
                ScanRunId = null,
                EventType = FindingEventType.Suppressed,
                OccurredUtc = new DateTime(2026, 10, 14, 9, 30, 0, DateTimeKind.Utc),
                Actor = "CONTOSO\\muham",
                Detail = "Only runs against the test database"
            };

            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                database.Execute("INSERT INTO Repositories (Id, AzureDevOpsId, ProjectName, Name, DefaultBranch) VALUES (4, 'A10AAA4B-2A48-403E-81DD-8724F07B3F85', 'Kudos Wall', 'ProblemApp', 'main')");
                database.Execute("INSERT INTO ScanRuns (Id, RepositoryId, Status, StartedUtc) VALUES (7, 4, 'Completed', '2026-10-12 02:00:00')");
                SampleFindings.Insert(database, SampleFindings.Make(1, 4));
                using (DashboardDbContext context = new DashboardDbContext(database.Options))
                {
                    context.FindingEvents.AddRange(detected, suppressed);
                    context.SaveChanges();
                }

                using (DashboardDbContext context = new DashboardDbContext(database.Options))
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(context.FindingEvents.Single(findingEvent => findingEvent.Id == 1), Is.EqualTo(detected).UsingPropertiesComparer());
                        Assert.That(context.FindingEvents.Single(findingEvent => findingEvent.Id == 2), Is.EqualTo(suppressed).UsingPropertiesComparer());
                        Assert.That(database.Scalar("SELECT EventType FROM FindingEvents WHERE Id = 1"), Is.EqualTo("Detected"));
                        Assert.That(database.Scalar("SELECT EventType FROM FindingEvents WHERE Id = 2"), Is.EqualTo("Suppressed"));
                    }
                }
            }
        }

        // Each FindingEvents column as RepoScanner's FindingEventConfiguration maps it (Issue 5 design, decision 6)
        [TestCase(nameof(FindingEvent.FindingId), null, null, false)]
        [TestCase(nameof(FindingEvent.ScanRunId), null, null, true)]
        [TestCase(nameof(FindingEvent.EventType), 20, false, false)]
        [TestCase(nameof(FindingEvent.OccurredUtc), null, null, false)]
        [TestCase(nameof(FindingEvent.Actor), 256, null, false)]
        [TestCase(nameof(FindingEvent.Detail), 1000, null, true)]
        public void Model_MapsFindingEventsColumnsAsRepoScanner(string column, int? maxLength, bool? isUnicode, bool isNullable)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                using (DashboardDbContext context = new DashboardDbContext(database.Options))
                {
                    IProperty? property = context.Model.FindEntityType(typeof(FindingEvent))?.FindProperty(column);

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(property, Is.Not.Null);
                        Assert.That(property?.GetMaxLength(), Is.EqualTo(maxLength));
                        Assert.That(property?.IsUnicode(), Is.EqualTo(isUnicode));
                        Assert.That(property?.IsNullable, Is.EqualTo(isNullable));
                    }
                }
            }
        }

        // ADR-019's rule, mapped as RepoScanner maps it, so the tests' SQLite database refuses a false positive with no reason
        // as SQL Server does (Issue 5 design, decision 7)
        [Test]
        public void Findings_SuppressedWithNoReason_IsRefusedByTheDatabase()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                using (DashboardDbContext context = new DashboardDbContext(database.Options))
                {
                    context.Findings.Add(SampleFindings.Make(1, 4, Severity.High, FindingStatus.Suppressed));

                    DbUpdateException exception = Assert.Throws<DbUpdateException>(() => context.SaveChanges())!;

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(exception.InnerException?.Message, Does.Contain("CK_Findings_SuppressionReason"));
                        Assert.That(database.Scalar("SELECT COUNT(*) FROM Findings"), Is.EqualTo(0L));
                    }
                }
            }
        }

        [Test]
        public void Findings_SuppressedWithAReason_IsSaved()
        {
            Finding suppressed = SampleFindings.Make(1, 4, Severity.High, FindingStatus.Suppressed);
            suppressed.SuppressionReason = "Only runs against the test database";

            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                SampleFindings.Insert(database, suppressed);

                using (DashboardDbContext context = new DashboardDbContext(database.Options))
                {
                    Finding finding = context.Findings.Single();

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(finding.Status, Is.EqualTo(FindingStatus.Suppressed));
                        Assert.That(finding.SuppressionReason, Is.EqualTo("Only runs against the test database"));
                    }
                }
            }
        }
    }
}
