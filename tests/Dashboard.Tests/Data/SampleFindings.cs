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

        // Saved through the model, as the other data tests arrange theirs (Issue 1 design, decision 8): the app itself never saves here
        public static void Insert(SqliteTestDatabase database, params Finding[] findings)
        {
            using (DashboardDbContext context = new DashboardDbContext(database.Options))
            {
                context.Findings.AddRange(findings);
                context.SaveChanges();
            }
        }
    }
}
