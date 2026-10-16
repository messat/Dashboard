using System;
using Dashboard.Data;

namespace Dashboard.Tests.Data
{
    // Findings for the data and page tests, so a test states only what it cares about and changes the rest with an object
    // initialiser (Issue 5 design, decision 5). The database insists on every column but the optional ones, so a row
    // built here is always complete.
    internal static class SampleFindings
    {
        // RepoScanner's CP001 message, with its Microsoft Learn address as the scanner writes it
        public const string Cp001Message = "SQL built by joining strings can allow SQL injection. Pass values as parameters, or use FromSql or ExecuteSql (CA2100: https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca2100)";

        // A code-pattern finding of rule CP001, first and last seen by the 02:00 scan on 2026-10-12. A Suppressed one has no
        // reason until the test gives it one, because the database refuses a suppression without one (decision 7).
        public static Finding Make(int id, int repositoryId, Severity severity = Severity.High, FindingStatus status = FindingStatus.Open)
        {
            DateTime seenUtc = new DateTime(2026, 10, 12, 2, 0, 0, DateTimeKind.Utc);
            return new Finding
            {
                Id = id,
                RepositoryId = repositoryId,
                ScannerType = ScannerType.CodePattern,
                RuleId = "CP001",
                Severity = severity,
                FilePath = "Data/UserRepository.cs",
                LineNumber = 12,
                Message = Cp001Message,
                Status = status,
                FirstSeenUtc = seenUtc,
                LastSeenUtc = seenUtc
            };
        }

        // A finding as the Findings page's grid reads it, of the sample repository with this Id: the same code-pattern finding
        // of rule CP001, first seen by the 02:00 scan on 2026-10-12 and last seen by the one on 2026-10-14, so at
        // 2026-10-15 12:00 it was seen "1 d ago". The times are of Unspecified kind, as SQL Server gives a datetime2 back.
        // A test changes what it cares about with "with".
        public static FindingRow Row(int id, int repositoryId, Severity severity = Severity.High, FindingState state = FindingState.Open)
        {
            Repository repository = SampleRepositories.WithId(repositoryId);
            return new FindingRow(
                id,
                repository.Id,
                repository.AzureDevOpsId,
                repository.ProjectName,
                repository.Name,
                severity,
                ScannerType.CodePattern,
                "CP001",
                "Data/UserRepository.cs",
                12,
                null,
                null,
                null,
                new DateTime(2026, 10, 12, 2, 0, 0, DateTimeKind.Unspecified),
                new DateTime(2026, 10, 14, 2, 0, 0, DateTimeKind.Unspecified),
                state,
                null);
        }

        // A finding as its own page reads it, of the sample repository with this Id: the same code-pattern finding as Row, first
        // seen by the 02:00 scan on 2026-10-12 and last seen by the one on 2026-10-14, with the one event every finding has,
        // Detected by the scanner when it was first seen. Its status follows its state, so a Suppressed one has no end date and
        // a reason, and a Resolved one the time it was resolved. The times are of Unspecified kind, as SQL Server gives a
        // datetime2 back. A test changes what it cares about with "with".
        public static FindingDetail Detail(int id, int repositoryId, Severity severity = Severity.High, FindingState state = FindingState.Open)
        {
            Repository repository = SampleRepositories.WithId(repositoryId);
            DateTime firstSeen = new DateTime(2026, 10, 12, 2, 0, 0, DateTimeKind.Unspecified);
            DateTime lastSeen = new DateTime(2026, 10, 14, 2, 0, 0, DateTimeKind.Unspecified);
            return new FindingDetail(
                id,
                severity,
                ScannerType.CodePattern,
                "CP001",
                "Data/UserRepository.cs",
                12,
                Cp001Message,
                null,
                null,
                null,
                null,
                state switch
                {
                    FindingState.Suppressed => FindingStatus.Suppressed,
                    FindingState.Resolved => FindingStatus.Resolved,
                    _ => FindingStatus.Open
                },
                state,
                firstSeen,
                lastSeen,
                state == FindingState.Resolved ? lastSeen : null,
                null,
                state == FindingState.Suppressed ? "alice" : null,
                state == FindingState.Suppressed ? "Not reachable from outside" : null,
                repository.Id,
                repository.AzureDevOpsId,
                repository.ProjectName,
                repository.Name,
                repository.DefaultBranch,
                false,
                new[] { Event(1, FindingEventType.Detected, firstSeen) });
        }

        // One line of a finding's history, by the scanner unless a test says who
        public static FindingEventRow Event(int id, FindingEventType type, DateTime occurredUtc, string actor = "scanner", string? detail = null)
        {
            return new FindingEventRow(id, type, occurredUtc, actor, detail);
        }

        // One page holding these rows, all of the findings that match, out of totalCount findings in all. A test that needs
        // more matching findings than the page holds builds the page itself.
        public static FindingPage PageOf(int totalCount, params FindingRow[] rows)
        {
            return new FindingPage(rows, rows.Length, totalCount);
        }

        // Saved through the model, as the other data tests arrange theirs (Issue 1 design, decision 8): the app itself never saves here
        public static void Insert(SqliteTestDatabase database, params Finding[] findings)
        {
            using (DashboardDbContext context = new DashboardDbContext(database.Options))
            {
                context.Findings.AddRange(findings);
                context.SaveChanges();
            }
        }

        // The events of findings already inserted, saved the same way. The model has no foreign key from an event to its
        // finding, so SQLite does not ask for one.
        public static void InsertEvents(SqliteTestDatabase database, params FindingEvent[] events)
        {
            using (DashboardDbContext context = new DashboardDbContext(database.Options))
            {
                context.FindingEvents.AddRange(events);
                context.SaveChanges();
            }
        }
    }
}
