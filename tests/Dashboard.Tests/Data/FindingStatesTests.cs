using System;
using System.Globalization;
using System.Linq;
using Dashboard.Data;
using NUnit.Framework;

namespace Dashboard.Tests.Data
{
    // The three states a finding is shown in, worked out in memory and in SQL by the same rule (Issue 5 design, decision 9)
    [TestFixture]
    public class FindingStatesTests
    {
        private static readonly DateTime Now = new DateTime(2026, 10, 15, 12, 0, 0, DateTimeKind.Utc);

        // The cases for both tests, with SuppressedUntilUtc as seconds from now so an attribute can hold it. An until date
        // at or before now is an expired false positive, which the next scan will reopen, so it is Open (decision 9;
        // reconciliation rule 6 also uses "at or before").
        [TestCase(FindingStatus.Open, null, FindingState.Open)]
        [TestCase(FindingStatus.Suppressed, null, FindingState.Suppressed)]
        [TestCase(FindingStatus.Suppressed, 1, FindingState.Suppressed)]
        [TestCase(FindingStatus.Suppressed, 0, FindingState.Open)]
        [TestCase(FindingStatus.Suppressed, -86400, FindingState.Open)]
        [TestCase(FindingStatus.Resolved, null, FindingState.Resolved)]
        // A stale date left on a row that is no longer Suppressed changes nothing
        [TestCase(FindingStatus.Open, 3600, FindingState.Open)]
        [TestCase(FindingStatus.Resolved, -3600, FindingState.Resolved)]
        public void Of_GivesEachState(FindingStatus status, int? suppressedUntilSecondsFromNow, FindingState expected)
        {
            DateTime? suppressedUntilUtc = UntilFromNow(suppressedUntilSecondsFromNow);

            FindingState state = FindingStates.Of(status, suppressedUntilUtc, Now);

            Assert.That(state, Is.EqualTo(expected));
        }

        // A date read back from the database has no Kind, so the comparison must not look at it
        [Test]
        public void Of_WithAnUnspecifiedKind_ComparesTheTimeOnly()
        {
            DateTime now = new DateTime(2026, 10, 15, 12, 0, 0, DateTimeKind.Utc);
            DateTime stored = new DateTime(2026, 10, 15, 12, 0, 0, DateTimeKind.Unspecified);

            Assert.That(FindingStates.Of(FindingStatus.Suppressed, stored, now), Is.EqualTo(FindingState.Open));
        }

        // The SQL says what Of says: a finding is picked by Is(state) exactly when Of gives that state, for every state
        [TestCase(FindingStatus.Open, null, FindingState.Open)]
        [TestCase(FindingStatus.Suppressed, null, FindingState.Suppressed)]
        [TestCase(FindingStatus.Suppressed, 1, FindingState.Suppressed)]
        [TestCase(FindingStatus.Suppressed, 0, FindingState.Open)]
        [TestCase(FindingStatus.Suppressed, -86400, FindingState.Open)]
        [TestCase(FindingStatus.Resolved, null, FindingState.Resolved)]
        [TestCase(FindingStatus.Open, 3600, FindingState.Open)]
        [TestCase(FindingStatus.Resolved, -3600, FindingState.Resolved)]
        public void Is_MatchesOf(FindingStatus status, int? suppressedUntilSecondsFromNow, FindingState expected)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepository(database);
                Finding finding = SampleFindings.Make(1, repositoryId: 4, Severity.High, status);
                finding.SuppressedUntilUtc = UntilFromNow(suppressedUntilSecondsFromNow);
                // The database refuses a Suppressed row with no reason (decision 7)
                finding.SuppressionReason = status == FindingStatus.Suppressed ? "Only runs against the test database" : null;
                SampleFindings.Insert(database, finding);

                using (DashboardDbContext context = new DashboardDbContext(database.Options))
                {
                    FindingState[] matched = Enum.GetValues<FindingState>()
                        .Where(state => context.Findings.Where(FindingStates.Is(state, Now)).Any())
                        .ToArray();

                    // Exactly one state picks the finding, and it is the one Of gives
                    Assert.That(matched, Is.EqualTo(new[] { expected }));
                }
            }
        }

        // An expired false positive is Open in SQL as well, and a current one is not
        [Test]
        public void Is_Open_PicksAnExpiredFalsePositiveButNotACurrentOne()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepository(database);
                SampleFindings.Insert(
                    database,
                    SampleFindings.Make(1, 4),
                    Suppressed(2, until: Now.AddDays(-1)),
                    Suppressed(3, until: Now),
                    Suppressed(4, until: Now.AddDays(1)),
                    Suppressed(5, until: null),
                    SampleFindings.Make(6, 4, Severity.High, FindingStatus.Resolved));

                using (DashboardDbContext context = new DashboardDbContext(database.Options))
                {
                    int[] open = context.Findings.Where(FindingStates.Is(FindingState.Open, Now)).Select(finding => finding.Id).OrderBy(id => id).ToArray();
                    int[] suppressed = context.Findings.Where(FindingStates.Is(FindingState.Suppressed, Now)).Select(finding => finding.Id).OrderBy(id => id).ToArray();
                    int[] resolved = context.Findings.Where(FindingStates.Is(FindingState.Resolved, Now)).Select(finding => finding.Id).OrderBy(id => id).ToArray();

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(open, Is.EqualTo(new[] { 1, 2, 3 }));
                        Assert.That(suppressed, Is.EqualTo(new[] { 4, 5 }));
                        Assert.That(resolved, Is.EqualTo(new[] { 6 }));
                    }
                }
            }
        }

        // A value the enum does not hold, such as one a later RepoScanner adds and the dashboard has not copied, is a bug to
        // see at once, not a state to guess (decision 9)
        [Test]
        public void Of_WithAStatusTheDashboardDoesNotKnow_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => FindingStates.Of((FindingStatus)99, null, Now));
        }

        [Test]
        public void Is_WithAStateTheDashboardDoesNotKnow_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => FindingStates.Is((FindingState)99, Now));
        }

        private static DateTime? UntilFromNow(int? seconds)
        {
            return seconds is int offset ? Now.AddSeconds(offset) : null;
        }

        private static Finding Suppressed(int id, DateTime? until)
        {
            Finding finding = SampleFindings.Make(id, repositoryId: 4, Severity.High, FindingStatus.Suppressed);
            finding.SuppressedUntilUtc = until;
            finding.SuppressionReason = "Only runs against the test database";
            return finding;
        }

        // The ProblemApp row, written as RepoScanner writes it (Issue 1 design, decision 8)
        private static void InsertRepository(SqliteTestDatabase database)
        {
            Repository row = SampleRepositories.WithId(4);
            database.Execute(string.Format(CultureInfo.InvariantCulture,
                "INSERT INTO Repositories (Id, AzureDevOpsId, ProjectName, Name, DefaultBranch) VALUES ({0}, '{1}', '{2}', '{3}', '{4}')",
                row.Id, row.AzureDevOpsId.ToString().ToUpperInvariant(), row.ProjectName, row.Name, row.DefaultBranch));
        }
    }
}
