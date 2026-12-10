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
    // The Findings page's read on SQLite: a page of findings with their repositories, filtered, ordered and paged in SQL,
    // and the repositories for the select (Issue 5 design, decisions 9, 11, 12, 13 and 26)
    [TestFixture]
    public class FindingQueriesTests
    {
        // The clock every test reads: the state of a false positive is judged against it (decision 9)
        private static readonly DateTime Now = new DateTime(2026, 10, 15, 12, 0, 0, DateTimeKind.Utc);

        private static readonly Severity[] NoSeverities = Array.Empty<Severity>();
        private static readonly ScannerType[] NoTypes = Array.Empty<ScannerType>();

        // Severity is stored as text, so ordering by the column would give Critical, High, Low, Medium. The ids are not in
        // severity order either, so only the rank puts these right (decision 12).
        [Test]
        public async Task ListAsync_OrdersWorstFirstNotAlphabetically()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                SampleFindings.Insert(
                    database,
                    SampleFindings.Make(1, 4, Severity.Low),
                    SampleFindings.Make(2, 4, Severity.Medium),
                    SampleFindings.Make(3, 4, Severity.Critical),
                    SampleFindings.Make(4, 4, Severity.High));

                FindingPage page = await Queries(database).ListAsync(FindingFilter.Default, 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Rows.Select(row => row.Severity), Is.EqualTo(new[] { Severity.Critical, Severity.High, Severity.Medium, Severity.Low }));
                    Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 3, 4, 2, 1 }));
                }
            }
        }

        // Within a severity the finding seen most recently comes first, whatever its Id, and severity still comes first: a
        // Low seen just now stays below a High seen last week
        [Test]
        public async Task ListAsync_ThenNewestLastSeen()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                SampleFindings.Insert(
                    database,
                    SeenOn(SampleFindings.Make(1, 4, Severity.High), lastSeen: new DateTime(2026, 10, 10, 2, 0, 0)),
                    SeenOn(SampleFindings.Make(2, 4, Severity.High), lastSeen: new DateTime(2026, 10, 14, 2, 0, 0)),
                    SeenOn(SampleFindings.Make(3, 4, Severity.High), lastSeen: new DateTime(2026, 10, 12, 2, 0, 0)),
                    SeenOn(SampleFindings.Make(4, 4, Severity.Low), lastSeen: new DateTime(2026, 10, 15, 2, 0, 0)));

                FindingPage page = await Queries(database).ListAsync(FindingFilter.Default, 0, 50, CancellationToken.None);

                Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 2, 3, 1, 4 }));
            }
        }

        // The tie-break stops rows swapping places between re-reads (decision 12)
        [Test]
        public async Task ListAsync_ThenHighestId()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                SampleFindings.Insert(
                    database,
                    SampleFindings.Make(5, 4),
                    SampleFindings.Make(7, 4),
                    SampleFindings.Make(6, 4));

                FindingPage page = await Queries(database).ListAsync(FindingFilter.Default, 0, 50, CancellationToken.None);

                Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 7, 6, 5 }));
            }
        }

        // Each row carries the repository the page draws, the tooltip's Azure DevOps ID, the columns the grid shows and the
        // state worked out at the clock's time (decisions 9 and 11)
        [Test]
        public async Task ListAsync_GivesEachRowItsRepositoryAndState()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                Finding package = SampleFindings.Make(1, 6, Severity.Critical, FindingStatus.Suppressed);
                package.ScannerType = ScannerType.Package;
                package.RuleId = "PKG001";
                package.FilePath = "src/Api/Api.csproj";
                package.LineNumber = null;
                package.PackageName = "System.Text.Json";
                package.PackageVersion = "8.0.3";
                package.AdvisoryUrl = "https://github.com/advisories/GHSA-hh2w-p6rv-4g7w";
                package.FirstSeenUtc = new DateTime(2026, 9, 24, 2, 3, 0, DateTimeKind.Utc);
                package.LastSeenUtc = new DateTime(2026, 10, 14, 2, 5, 0, DateTimeKind.Utc);
                package.SuppressedUntilUtc = new DateTime(2026, 11, 12, 0, 0, 0, DateTimeKind.Utc);
                package.SuppressionReason = "Only runs against the test database";
                Finding code = SampleFindings.Make(2, 4, Severity.Medium);
                SampleFindings.Insert(database, package, code);

                FindingPage page = await Queries(database).ListAsync(new FindingFilter(null, NoSeverities, NoTypes, null, null), 0, 50, CancellationToken.None);

                FindingRow packageRow = page.Rows.Single(row => row.Id == 1);
                FindingRow codeRow = page.Rows.Single(row => row.Id == 2);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(packageRow.RepositoryId, Is.EqualTo(6));
                    Assert.That(packageRow.AzureDevOpsId, Is.EqualTo(Guid.Parse("36c582af-93e3-1074-ddb1-59e2d924a496")));
                    Assert.That(packageRow.ProjectName, Is.EqualTo("Kudos Wall"));
                    Assert.That(packageRow.RepositoryName, Is.EqualTo("victim-repo"));
                    Assert.That(packageRow.Severity, Is.EqualTo(Severity.Critical));
                    Assert.That(packageRow.ScannerType, Is.EqualTo(ScannerType.Package));
                    Assert.That(packageRow.RuleId, Is.EqualTo("PKG001"));
                    Assert.That(packageRow.FilePath, Is.EqualTo("src/Api/Api.csproj"));
                    Assert.That(packageRow.LineNumber, Is.Null);
                    Assert.That(packageRow.PackageName, Is.EqualTo("System.Text.Json"));
                    Assert.That(packageRow.PackageVersion, Is.EqualTo("8.0.3"));
                    Assert.That(packageRow.AdvisoryUrl, Is.EqualTo("https://github.com/advisories/GHSA-hh2w-p6rv-4g7w"));
                    Assert.That(packageRow.FirstSeenUtc, Is.EqualTo(new DateTime(2026, 9, 24, 2, 3, 0)));
                    Assert.That(packageRow.LastSeenUtc, Is.EqualTo(new DateTime(2026, 10, 14, 2, 5, 0)));
                    Assert.That(packageRow.State, Is.EqualTo(FindingState.Suppressed));
                    Assert.That(packageRow.SuppressedUntilUtc, Is.EqualTo(new DateTime(2026, 11, 12, 0, 0, 0)));

                    Assert.That(codeRow.RepositoryId, Is.EqualTo(4));
                    Assert.That(codeRow.RepositoryName, Is.EqualTo("ProblemApp"));
                    Assert.That(codeRow.ScannerType, Is.EqualTo(ScannerType.CodePattern));
                    Assert.That(codeRow.RuleId, Is.EqualTo("CP001"));
                    Assert.That(codeRow.FilePath, Is.EqualTo("Data/UserRepository.cs"));
                    Assert.That(codeRow.LineNumber, Is.EqualTo(12));
                    Assert.That(codeRow.PackageName, Is.Null);
                    Assert.That(codeRow.State, Is.EqualTo(FindingState.Open));
                    Assert.That(codeRow.SuppressedUntilUtc, Is.Null);
                }
            }
        }

        // By Repositories.Id, not by name: the two victim-repo rows in Kudos Wall are told apart by it
        [Test]
        public async Task ListAsync_FiltersByRepository()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                SampleFindings.Insert(
                    database,
                    SampleFindings.Make(1, 1),
                    SampleFindings.Make(2, 6),
                    SampleFindings.Make(3, 4),
                    SampleFindings.Make(4, 6));

                FindingPage page = await Queries(database).ListAsync(FindingFilter.Default with { RepositoryId = 6 }, 0, 50, CancellationToken.None);

                Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 4, 2 }));
            }
        }

        // Any of the chosen severities, and none chosen means every severity (decision 16)
        [Test]
        public async Task ListAsync_FiltersBySeverities()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                SampleFindings.Insert(
                    database,
                    SampleFindings.Make(1, 4, Severity.Low),
                    SampleFindings.Make(2, 4, Severity.Medium),
                    SampleFindings.Make(3, 4, Severity.Critical),
                    SampleFindings.Make(4, 4, Severity.High));
                FindingQueries queries = Queries(database);

                FindingPage none = await queries.ListAsync(FindingFilter.Default, 0, 50, CancellationToken.None);
                FindingPage one = await queries.ListAsync(FindingFilter.Default with { Severities = new[] { Severity.Medium } }, 0, 50, CancellationToken.None);
                FindingPage two = await queries.ListAsync(FindingFilter.Default with { Severities = new[] { Severity.Low, Severity.Critical } }, 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(none.Rows.Select(row => row.Id), Is.EqualTo(new[] { 3, 4, 2, 1 }));
                    Assert.That(one.Rows.Select(row => row.Id), Is.EqualTo(new[] { 2 }));
                    Assert.That(two.Rows.Select(row => row.Id), Is.EqualTo(new[] { 3, 1 }));
                }
            }
        }

        // Any of the chosen types, and none chosen means every type. Type is stored as text, as the name.
        [Test]
        public async Task ListAsync_FiltersByTypes()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                SampleFindings.Insert(
                    database,
                    OfType(SampleFindings.Make(1, 4), ScannerType.Secret),
                    OfType(SampleFindings.Make(2, 4), ScannerType.Package),
                    OfType(SampleFindings.Make(3, 4), ScannerType.CodePattern),
                    OfType(SampleFindings.Make(4, 4), ScannerType.Package));
                FindingQueries queries = Queries(database);

                FindingPage none = await queries.ListAsync(FindingFilter.Default, 0, 50, CancellationToken.None);
                FindingPage packages = await queries.ListAsync(FindingFilter.Default with { Types = new[] { ScannerType.Package } }, 0, 50, CancellationToken.None);
                FindingPage secretsAndCode = await queries.ListAsync(FindingFilter.Default with { Types = new[] { ScannerType.Secret, ScannerType.CodePattern } }, 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(none.Rows.Select(row => row.Id), Is.EqualTo(new[] { 4, 3, 2, 1 }));
                    Assert.That(packages.Rows.Select(row => row.Id), Is.EqualTo(new[] { 4, 2 }));
                    Assert.That(secretsAndCode.Rows.Select(row => row.Id), Is.EqualTo(new[] { 3, 1 }));
                }
            }
        }

        [Test]
        public async Task ListAsync_FiltersByRepositorySeverityAndTypeTogether()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                SampleFindings.Insert(
                    database,
                    OfType(SampleFindings.Make(1, 4, Severity.High), ScannerType.Package),
                    OfType(SampleFindings.Make(2, 1, Severity.High), ScannerType.Package),
                    OfType(SampleFindings.Make(3, 4, Severity.Low), ScannerType.Package),
                    OfType(SampleFindings.Make(4, 4, Severity.High), ScannerType.Secret));

                FindingFilter filter = new FindingFilter(4, new[] { Severity.High }, new[] { ScannerType.Package }, FindingState.Open, null);
                FindingPage page = await Queries(database).ListAsync(filter, 0, 50, CancellationToken.None);

                Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 1 }));
            }
        }

        // Open is the default, and it includes a false positive whose date has passed: until the next scan reopens it,
        // the database still says Suppressed (decision 9; RepoScanner ADR-019)
        [Test]
        public async Task ListAsync_ByDefault_GivesOpenIncludingAnExpiredFalsePositive()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                InsertOneOfEachState(database);

                FindingPage page = await Queries(database).ListAsync(FindingFilter.Default, 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    // Open, expired a day ago, and expired exactly now
                    Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 3, 2, 1 }));
                    Assert.That(page.Rows.Select(row => row.State), Is.All.EqualTo(FindingState.Open));
                }
            }
        }

        [Test]
        public async Task ListAsync_Suppressed_GivesOnlyCurrentFalsePositives()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                InsertOneOfEachState(database);

                FindingPage page = await Queries(database).ListAsync(FindingFilter.Default with { State = FindingState.Suppressed }, 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    // Until tomorrow, and permanent (no date)
                    Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 5, 4 }));
                    Assert.That(page.Rows.Select(row => row.State), Is.All.EqualTo(FindingState.Suppressed));
                }
            }
        }

        [Test]
        public async Task ListAsync_Resolved_GivesOnlyResolved()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                InsertOneOfEachState(database);

                FindingPage page = await Queries(database).ListAsync(FindingFilter.Default with { State = FindingState.Resolved }, 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 6 }));
                    Assert.That(page.Rows.Single().State, Is.EqualTo(FindingState.Resolved));
                }
            }
        }

        // A null state is All, and each row still says which state it is in
        [Test]
        public async Task ListAsync_All_GivesEveryState()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                InsertOneOfEachState(database);

                FindingPage page = await Queries(database).ListAsync(FindingFilter.Default with { State = null }, 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 6, 5, 4, 3, 2, 1 }));
                    Assert.That(
                        page.Rows.Select(row => row.State),
                        Is.EqualTo(new[] { FindingState.Resolved, FindingState.Suppressed, FindingState.Suppressed, FindingState.Open, FindingState.Open, FindingState.Open }));
                }
            }
        }

        // The page's four searched columns, each by a word only that column holds (decision 26)
        [Test]
        public async Task ListAsync_SearchesPathMessagePackageAndAdvisory()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                InsertSearchRows(database);
                FindingQueries queries = Queries(database);

                FindingPage path = await queries.ListAsync(Searching("invoice"), 0, 50, CancellationToken.None);
                FindingPage message = await queries.ListAsync(Searching("unreachable"), 0, 50, CancellationToken.None);
                FindingPage package = await queries.ListAsync(Searching("newtonsoft"), 0, 50, CancellationToken.None);
                FindingPage advisory = await queries.ListAsync(Searching("5crp"), 0, 50, CancellationToken.None);
                FindingPage nothing = await queries.ListAsync(Searching("no such text"), 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(path.Rows.Select(row => row.Id), Is.EqualTo(new[] { 1 }));
                    Assert.That(message.Rows.Select(row => row.Id), Is.EqualTo(new[] { 2 }));
                    Assert.That(package.Rows.Select(row => row.Id), Is.EqualTo(new[] { 3 }));
                    Assert.That(advisory.Rows.Select(row => row.Id), Is.EqualTo(new[] { 3 }));
                    Assert.That(nothing.Rows, Is.Empty);
                }
            }
        }

        // The rule titles live in code, so the match is on the rule id: "catch" finds a CP006 whose own text never says
        // catch (decision 26)
        [Test]
        public async Task ListAsync_SearchesRuleTitles()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                InsertSearchRows(database);
                FindingQueries queries = Queries(database);

                FindingPage catchBlock = await queries.ListAsync(Searching("catch"), 0, 50, CancellationToken.None);
                FindingPage weak = await queries.ListAsync(Searching("weak alg"), 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(catchBlock.Rows.Select(row => row.Id), Is.EqualTo(new[] { 4 }));
                    Assert.That(catchBlock.Rows.Single().RuleId, Is.EqualTo("CP006"));
                    Assert.That(weak.Rows.Select(row => row.Id), Is.EqualTo(new[] { 5 }));
                }
            }
        }

        // A title match and a text match are alternatives, not both required
        [Test]
        public async Task ListAsync_SearchGivesATitleMatchAndATextMatchTogether()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                Finding byPath = SampleFindings.Make(1, 4);
                byPath.FilePath = "src/Handlers/CatchAll.cs";
                Finding byTitle = SampleFindings.Make(2, 4);
                byTitle.RuleId = "CP006";
                byTitle.FilePath = "src/Errors.cs";
                byTitle.Message = "Errors are hidden";
                Finding neither = SampleFindings.Make(3, 4);
                SampleFindings.Insert(database, byPath, byTitle, neither);

                FindingPage page = await Queries(database).ListAsync(Searching("catch"), 0, 50, CancellationToken.None);

                Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 2, 1 }));
            }
        }

        // The search narrows the other filters, it does not replace them
        [Test]
        public async Task ListAsync_SearchAppliesTogetherWithTheOtherFilters()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                Finding resolved = SampleFindings.Make(1, 4, Severity.High, FindingStatus.Resolved);
                resolved.FilePath = "src/Billing/Invoice.cs";
                Finding open = SampleFindings.Make(2, 4);
                open.FilePath = "src/Billing/Receipt.cs";
                SampleFindings.Insert(database, resolved, open);

                FindingPage page = await Queries(database).ListAsync(FindingFilter.Default with { Search = "billing" }, 0, 50, CancellationToken.None);

                // The resolved one matches the text but not the default Open state
                Assert.That(page.Rows.Select(row => row.Id), Is.EqualTo(new[] { 2 }));
            }
        }

        [Test]
        public async Task ListAsync_SearchIgnoresCase()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                InsertSearchRows(database);
                FindingQueries queries = Queries(database);

                FindingPage path = await queries.ListAsync(Searching("INVOICE"), 0, 50, CancellationToken.None);
                FindingPage title = await queries.ListAsync(Searching("CATCH"), 0, 50, CancellationToken.None);
                FindingPage package = await queries.ListAsync(Searching("NewtonSoft.JSON"), 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(path.Rows.Select(row => row.Id), Is.EqualTo(new[] { 1 }));
                    Assert.That(title.Rows.Select(row => row.Id), Is.EqualTo(new[] { 4 }));
                    Assert.That(package.Rows.Select(row => row.Id), Is.EqualTo(new[] { 3 }));
                }
            }
        }

        // The text is trimmed, and nothing but spaces is no search (decision 26)
        [Test]
        public async Task ListAsync_SearchIsTrimmed_AndBlankMeansNoSearch()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                InsertSearchRows(database);
                FindingQueries queries = Queries(database);

                FindingPage padded = await queries.ListAsync(Searching("  invoice  "), 0, 50, CancellationToken.None);
                FindingPage blank = await queries.ListAsync(Searching("   "), 0, 50, CancellationToken.None);
                FindingPage empty = await queries.ListAsync(Searching(""), 0, 50, CancellationToken.None);
                FindingPage nothing = await queries.ListAsync(FindingFilter.Default, 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(padded.Rows.Select(row => row.Id), Is.EqualTo(new[] { 1 }));
                    Assert.That(blank.MatchingCount, Is.EqualTo(nothing.MatchingCount));
                    Assert.That(empty.MatchingCount, Is.EqualTo(nothing.MatchingCount));
                    Assert.That(nothing.MatchingCount, Is.EqualTo(5));
                }
            }
        }

        // LIKE's own wildcards are matched as themselves: "%" finds only a path holding a percent sign, not every path,
        // and "_" only one holding an underscore, not any single character (decision 26)
        [Test]
        public async Task ListAsync_SearchMatchesPercentAndUnderscoreLiterally()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                SampleFindings.Insert(
                    database,
                    WithPath(SampleFindings.Make(1, 4), "src/100%/a.cs"),
                    WithPath(SampleFindings.Make(2, 4), "src/50-off/a.cs"),
                    WithPath(SampleFindings.Make(3, 4), "src/Hello_World.cs"),
                    WithPath(SampleFindings.Make(4, 4), "src/HelloXWorld.cs"));
                FindingQueries queries = Queries(database);

                FindingPage percent = await queries.ListAsync(Searching("%"), 0, 50, CancellationToken.None);
                FindingPage percentInContext = await queries.ListAsync(Searching("100%"), 0, 50, CancellationToken.None);
                FindingPage underscore = await queries.ListAsync(Searching("_"), 0, 50, CancellationToken.None);
                FindingPage underscoreInContext = await queries.ListAsync(Searching("o_W"), 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(percent.Rows.Select(row => row.Id), Is.EqualTo(new[] { 1 }));
                    Assert.That(percentInContext.Rows.Select(row => row.Id), Is.EqualTo(new[] { 1 }));
                    Assert.That(underscore.Rows.Select(row => row.Id), Is.EqualTo(new[] { 3 }));
                    Assert.That(underscoreInContext.Rows.Select(row => row.Id), Is.EqualTo(new[] { 3 }));
                }
            }
        }

        // "[" opens a character class in SQL Server's LIKE, and "\" is the escape character itself, so both are escaped:
        // "[id]" finds the path with brackets and not every path holding an i or a d, and "\win" finds the path with a
        // backslash and not one holding "win" (decision 26)
        [Test]
        public async Task ListAsync_SearchMatchesBracketAndBackslashLiterally()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                SampleFindings.Insert(
                    database,
                    WithPath(SampleFindings.Make(1, 4), "src/[id]/page.cs"),
                    WithPath(SampleFindings.Make(2, 4), "src/i/page.cs"),
                    WithPath(SampleFindings.Make(3, 4), "src\\win\\a.cs"),
                    WithPath(SampleFindings.Make(4, 4), "src/win/a.cs"));
                FindingQueries queries = Queries(database);

                FindingPage bracket = await queries.ListAsync(Searching("[id]"), 0, 50, CancellationToken.None);
                FindingPage backslash = await queries.ListAsync(Searching("\\win"), 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(bracket.Rows.Select(row => row.Id), Is.EqualTo(new[] { 1 }));
                    Assert.That(backslash.Rows.Select(row => row.Id), Is.EqualTo(new[] { 3 }));
                }
            }
        }

        // The page reads only its own rows: skipped and taken in the severity order
        [Test]
        public async Task ListAsync_SkipsAndTakes()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                InsertFiveFindings(database);
                FindingQueries queries = Queries(database);

                FindingPage lastPage = await queries.ListAsync(FindingFilter.Default, 3, 50, CancellationToken.None);
                FindingPage middle = await queries.ListAsync(FindingFilter.Default, 1, 2, CancellationToken.None);
                FindingPage beyond = await queries.ListAsync(FindingFilter.Default, 10, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    // Critical id 5, then the Highs by newest seen (id 4, 3), then the Mediums and the Low
                    Assert.That(lastPage.Rows.Select(row => row.Id), Is.EqualTo(new[] { 2, 1 }));
                    Assert.That(middle.Rows.Select(row => row.Id), Is.EqualTo(new[] { 4, 3 }));
                    Assert.That(beyond.Rows, Is.Empty);
                }
            }
        }

        // MatchingCount is what the paginator and "3 findings, filtered from 5" count, and TotalCount is the "from 5":
        // every finding, Suppressed and Resolved too (decision 11)
        [Test]
        public async Task ListAsync_CountsMatchingAndTotal()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                InsertOneOfEachState(database);
                FindingQueries queries = Queries(database);

                FindingPage open = await queries.ListAsync(FindingFilter.Default, 0, 50, CancellationToken.None);
                FindingPage all = await queries.ListAsync(FindingFilter.Default with { State = null }, 0, 50, CancellationToken.None);
                FindingPage resolved = await queries.ListAsync(FindingFilter.Default with { State = FindingState.Resolved }, 0, 50, CancellationToken.None);
                FindingPage otherRepository = await queries.ListAsync(FindingFilter.Default with { RepositoryId = 1 }, 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(open.MatchingCount, Is.EqualTo(3));
                    Assert.That(open.TotalCount, Is.EqualTo(6));
                    Assert.That(all.MatchingCount, Is.EqualTo(6));
                    Assert.That(all.TotalCount, Is.EqualTo(6));
                    Assert.That(resolved.MatchingCount, Is.EqualTo(1));
                    Assert.That(resolved.TotalCount, Is.EqualTo(6));
                    Assert.That(otherRepository.MatchingCount, Is.Zero);
                    Assert.That(otherRepository.TotalCount, Is.EqualTo(6));
                }
            }
        }

        // The counts cover every match, not only the page taken
        [Test]
        public async Task ListAsync_CountsFindingsBeyondThePageTaken()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                InsertFiveFindings(database);

                FindingPage page = await Queries(database).ListAsync(FindingFilter.Default, 0, 2, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Rows, Has.Count.EqualTo(2));
                    Assert.That(page.MatchingCount, Is.EqualTo(5));
                    Assert.That(page.TotalCount, Is.EqualTo(5));
                }
            }
        }

        [Test]
        public async Task ListAsync_WithNoFindings_GivesAnEmptyPage()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);

                FindingPage page = await Queries(database).ListAsync(FindingFilter.Default, 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Rows, Is.Empty);
                    Assert.That(page.MatchingCount, Is.Zero);
                    Assert.That(page.TotalCount, Is.Zero);
                }
            }
        }

        // The state is judged at the clock's time, so moving the clock past a false positive's date reopens it, with no
        // change to the database
        [Test]
        public async Task ListAsync_JudgesTheStateAtTheClocksTime()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                Finding falsePositive = SampleFindings.Make(1, 4, Severity.High, FindingStatus.Suppressed);
                falsePositive.SuppressedUntilUtc = new DateTime(2026, 10, 16, 0, 0, 0, DateTimeKind.Utc);
                falsePositive.SuppressionReason = "Only runs against the test database";
                SampleFindings.Insert(database, falsePositive);
                FakeTimeProvider clock = new FakeTimeProvider(new DateTimeOffset(Now));
                FindingQueries queries = new FindingQueries(database.CreateFactory(), clock);

                FindingPage before = await queries.ListAsync(FindingFilter.Default, 0, 50, CancellationToken.None);
                clock.SetUtcNow(new DateTimeOffset(2026, 10, 16, 0, 0, 0, TimeSpan.Zero));
                FindingPage after = await queries.ListAsync(FindingFilter.Default, 0, 50, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(before.Rows, Is.Empty);
                    Assert.That(after.Rows.Select(row => row.Id), Is.EqualTo(new[] { 1 }));
                    Assert.That(after.Rows.Single().State, Is.EqualTo(FindingState.Open));
                }
            }
        }

        // A negative skip or a take below one is a bug in the page, not an empty page
        [TestCase(-1, 50)]
        [TestCase(0, 0)]
        public void ListAsync_WithANegativeSkipOrNoTake_Throws(int skip, int take)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                FindingQueries queries = Queries(database);

                ArgumentOutOfRangeException? thrown = Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => queries.ListAsync(FindingFilter.Default, skip, take, CancellationToken.None));

                Assert.That(thrown?.ParamName, Is.EqualTo(skip < 0 ? "skip" : "take"));
            }
        }

        // Every repository for the select, with or without findings, as Repositories sorts them: by name, then project,
        // then Azure DevOps ID, so options never swap places between re-reads (Issue 3 design, decision 13)
        [Test]
        public async Task ListRepositoriesAsync_GivesEveryRepositoryInOrder()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                // Only repository 1 has a finding, so most of the six have none
                SampleFindings.Insert(database, SampleFindings.Make(1, 1));

                IReadOnlyList<RepositoryOption> options = await Queries(database).ListRepositoriesAsync(CancellationToken.None);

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

        // The select reads the same list as Scan activity's, from the one piece of code (decision 11)
        [Test]
        public async Task ListRepositoriesAsync_MatchesScanActivitysSelect()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);

                IReadOnlyList<RepositoryOption> fromFindings = await Queries(database).ListRepositoriesAsync(CancellationToken.None);
                IReadOnlyList<RepositoryOption> fromScanRuns = await new ScanRunQueries(database.CreateFactory()).ListRepositoriesAsync(CancellationToken.None);

                Assert.That(fromFindings, Is.EqualTo(fromScanRuns));
            }
        }

        // One finding with every column the page draws, and the repository it belongs to (Issue 5 design, decisions 5 and 11).
        // Every optional column is set, so none is left out of the read; the false positive's end date is in the future, so
        // its state is Suppressed.
        [Test]
        public async Task GetAsync_GivesEveryColumnAndItsRepository()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                SampleFindings.Insert(database, new Finding
                {
                    Id = 40,
                    RepositoryId = 4,
                    ScannerType = ScannerType.Package,
                    RuleId = "PKG001",
                    Severity = Severity.Critical,
                    FilePath = "src/Api/Api.csproj",
                    LineNumber = 12,
                    Message = "A known vulnerability was found",
                    MaskedPreview = "MIIE****",
                    PackageName = "Newtonsoft.Json",
                    PackageVersion = "12.0.1",
                    AdvisoryUrl = "https://github.com/advisories/GHSA-5crp-9r3c-p9vr",
                    Status = FindingStatus.Suppressed,
                    FirstSeenUtc = new DateTime(2026, 9, 24, 2, 3, 0, DateTimeKind.Utc),
                    LastSeenUtc = new DateTime(2026, 10, 14, 2, 0, 0, DateTimeKind.Utc),
                    ResolvedUtc = new DateTime(2026, 10, 1, 2, 0, 0, DateTimeKind.Utc),
                    SuppressedUntilUtc = new DateTime(2026, 11, 12, 0, 0, 0, DateTimeKind.Utc),
                    SuppressedBy = "alice",
                    SuppressionReason = "Test fixture"
                });

                FindingDetail? detail = await Queries(database).GetAsync(40, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(detail, Is.Not.Null);
                    Assert.That(detail?.Id, Is.EqualTo(40));
                    Assert.That(detail?.Severity, Is.EqualTo(Severity.Critical));
                    Assert.That(detail?.ScannerType, Is.EqualTo(ScannerType.Package));
                    Assert.That(detail?.RuleId, Is.EqualTo("PKG001"));
                    Assert.That(detail?.FilePath, Is.EqualTo("src/Api/Api.csproj"));
                    Assert.That(detail?.LineNumber, Is.EqualTo(12));
                    Assert.That(detail?.Message, Is.EqualTo("A known vulnerability was found"));
                    Assert.That(detail?.MaskedPreview, Is.EqualTo("MIIE****"));
                    Assert.That(detail?.PackageName, Is.EqualTo("Newtonsoft.Json"));
                    Assert.That(detail?.PackageVersion, Is.EqualTo("12.0.1"));
                    Assert.That(detail?.AdvisoryUrl, Is.EqualTo("https://github.com/advisories/GHSA-5crp-9r3c-p9vr"));
                    Assert.That(detail?.Status, Is.EqualTo(FindingStatus.Suppressed));
                    Assert.That(detail?.State, Is.EqualTo(FindingState.Suppressed));
                    Assert.That(detail?.FirstSeenUtc, Is.EqualTo(new DateTime(2026, 9, 24, 2, 3, 0)));
                    Assert.That(detail?.LastSeenUtc, Is.EqualTo(new DateTime(2026, 10, 14, 2, 0, 0)));
                    Assert.That(detail?.ResolvedUtc, Is.EqualTo(new DateTime(2026, 10, 1, 2, 0, 0)));
                    Assert.That(detail?.SuppressedUntilUtc, Is.EqualTo(new DateTime(2026, 11, 12, 0, 0, 0)));
                    Assert.That(detail?.SuppressedBy, Is.EqualTo("alice"));
                    Assert.That(detail?.SuppressionReason, Is.EqualTo("Test fixture"));
                    Assert.That(detail?.RepositoryId, Is.EqualTo(4));
                    Assert.That(detail?.AzureDevOpsId, Is.EqualTo(Guid.Parse("a10aaa4b-2a48-403e-81dd-8724f07b3f85")));
                    Assert.That(detail?.ProjectName, Is.EqualTo("Kudos Wall"));
                    Assert.That(detail?.RepositoryName, Is.EqualTo("ProblemApp"));
                    Assert.That(detail?.DefaultBranch, Is.EqualTo("main"));
                    Assert.That(detail?.IsTwin, Is.False);
                    Assert.That(detail?.Events, Is.Empty);
                }
            }
        }

        // The columns only some findings have come back as null, not as empty text or zero
        [Test]
        public async Task GetAsync_ForACodePattern_GivesNullForWhatItDoesNotHave()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                Finding finding = SampleFindings.Make(40, 4);
                finding.LineNumber = null;
                SampleFindings.Insert(database, finding);

                FindingDetail? detail = await Queries(database).GetAsync(40, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(detail?.LineNumber, Is.Null);
                    Assert.That(detail?.MaskedPreview, Is.Null);
                    Assert.That(detail?.PackageName, Is.Null);
                    Assert.That(detail?.PackageVersion, Is.Null);
                    Assert.That(detail?.AdvisoryUrl, Is.Null);
                    Assert.That(detail?.ResolvedUtc, Is.Null);
                    Assert.That(detail?.SuppressedUntilUtc, Is.Null);
                    Assert.That(detail?.SuppressedBy, Is.Null);
                    Assert.That(detail?.SuppressionReason, Is.Null);
                    Assert.That(detail?.State, Is.EqualTo(FindingState.Open));
                }
            }
        }

        // The state is worked out by the one rule the grid uses, against the injected clock: a false positive whose date is
        // at or before now is Open (decision 9)
        [TestCase(FindingStatus.Open, null, FindingState.Open)]
        [TestCase(FindingStatus.Resolved, null, FindingState.Resolved)]
        [TestCase(FindingStatus.Suppressed, null, FindingState.Suppressed)]
        [TestCase(FindingStatus.Suppressed, 1, FindingState.Suppressed)]
        [TestCase(FindingStatus.Suppressed, 0, FindingState.Open)]
        [TestCase(FindingStatus.Suppressed, -1, FindingState.Open)]
        public async Task GetAsync_GivesTheStateByTheClock(FindingStatus status, int? untilDaysFromNow, FindingState expected)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                Finding finding = SampleFindings.Make(40, 4, Severity.High, status);
                finding.SuppressedUntilUtc = untilDaysFromNow is int days ? Now.AddDays(days) : null;
                finding.SuppressionReason = status == FindingStatus.Suppressed ? "Only runs against the test database" : null;
                SampleFindings.Insert(database, finding);

                FindingDetail? detail = await Queries(database).GetAsync(40, CancellationToken.None);

                Assert.That(detail?.State, Is.EqualTo(expected));
            }
        }

        // Newest OccurredUtc first, and of two at the same moment the highest Id first, so the history never swaps rows
        // between re-reads (decision 11). The events of another finding are not this finding's.
        [Test]
        public async Task GetAsync_GivesEventsNewestFirst()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                SampleFindings.Insert(database, SampleFindings.Make(40, 4), SampleFindings.Make(41, 4));
                SampleFindings.InsertEvents(
                    database,
                    new FindingEvent { Id = 3, FindingId = 40, EventType = FindingEventType.Resolved, OccurredUtc = new DateTime(2026, 10, 14, 2, 0, 0, DateTimeKind.Utc), Actor = "scanner" },
                    new FindingEvent { Id = 1, FindingId = 40, EventType = FindingEventType.Detected, OccurredUtc = new DateTime(2026, 10, 12, 2, 0, 0, DateTimeKind.Utc), Actor = "scanner" },
                    new FindingEvent { Id = 5, FindingId = 41, EventType = FindingEventType.Detected, OccurredUtc = new DateTime(2026, 10, 15, 2, 0, 0, DateTimeKind.Utc), Actor = "scanner" },
                    new FindingEvent { Id = 4, FindingId = 40, EventType = FindingEventType.Reopened, OccurredUtc = new DateTime(2026, 10, 14, 2, 0, 0, DateTimeKind.Utc), Actor = "scanner" },
                    new FindingEvent { Id = 2, FindingId = 40, EventType = FindingEventType.Suppressed, OccurredUtc = new DateTime(2026, 10, 13, 9, 30, 0, DateTimeKind.Utc), Actor = "alice", Detail = "Not a real key" });

                FindingDetail? detail = await Queries(database).GetAsync(40, CancellationToken.None);

                IReadOnlyList<FindingEventRow> events = detail?.Events ?? Array.Empty<FindingEventRow>();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(events.Select(row => row.Id), Is.EqualTo(new[] { 4, 3, 2, 1 }));
                    Assert.That(events.Select(row => row.EventType), Is.EqualTo(new[] { FindingEventType.Reopened, FindingEventType.Resolved, FindingEventType.Suppressed, FindingEventType.Detected }));
                    Assert.That(events[2].OccurredUtc, Is.EqualTo(new DateTime(2026, 10, 13, 9, 30, 0)));
                    Assert.That(events[2].Actor, Is.EqualTo("alice"));
                    Assert.That(events[2].Detail, Is.EqualTo("Not a real key"));
                    Assert.That(events[3].Actor, Is.EqualTo("scanner"));
                    Assert.That(events[3].Detail, Is.Null);
                }
            }
        }

        // A repository is a twin when another has the same name and project, ignoring case, as RepositoryLabel.Twins works
        // it out for the grid; the same name in another project is not one. Repositories 1 and 6 are the local database's two
        // victim-repo rows; 7 repeats ProblemApp in capitals, and 8 repeats Kudos-Wall in another project.
        [TestCase(1, true)]
        [TestCase(6, true)]
        [TestCase(4, true)]
        [TestCase(7, true)]
        [TestCase(3, false)]
        [TestCase(8, false)]
        [TestCase(2, false)]
        public async Task GetAsync_MarksATwin(int repositoryId, bool expected)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                database.Execute("INSERT INTO Repositories (Id, AzureDevOpsId, ProjectName, Name, DefaultBranch) VALUES (7, '2E1C7B55-6F43-4B0B-9C1E-0D2B6B5A7E11', 'KUDOS WALL', 'PROBLEMAPP', 'main')");
                database.Execute("INSERT INTO Repositories (Id, AzureDevOpsId, ProjectName, Name, DefaultBranch) VALUES (8, '9A7D1E3C-1B52-4C3F-8E67-5F0A2D4B6C80', 'Other Project', 'Kudos-Wall', 'main')");
                SampleFindings.Insert(database, SampleFindings.Make(40, repositoryId));

                FindingDetail? detail = await Queries(database).GetAsync(40, CancellationToken.None);

                Assert.That(detail?.IsTwin, Is.EqualTo(expected));
            }
        }

        // A finding is never deleted, so an Id no finding has is a wrong link, and the page says so (decision 38)
        [Test]
        public async Task GetAsync_ForAnUnknownId_IsNull()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                InsertRepositories(database);
                SampleFindings.Insert(database, SampleFindings.Make(40, 4));

                FindingDetail? detail = await Queries(database).GetAsync(9999, CancellationToken.None);

                Assert.That(detail, Is.Null);
            }
        }

        // The model never maps the secret's hash or the scanner's fingerprint, and the finding's own page must never be able to
        // show one: nothing on the record is named for either (decision 5)
        [Test]
        public void FindingDetail_HasNoMemberForAHashOrAFingerprint()
        {
            IEnumerable<string> names = typeof(FindingDetail).GetProperties().Select(property => property.Name);

            Assert.That(names, Has.None.Matches<string>(name => name.Contains("Hash", StringComparison.OrdinalIgnoreCase) || name.Contains("Fingerprint", StringComparison.OrdinalIgnoreCase)));
        }

        private static FindingQueries Queries(SqliteTestDatabase database)
        {
            return new FindingQueries(database.CreateFactory(), new FakeTimeProvider(new DateTimeOffset(Now)));
        }

        // Every state and nothing else but the text, so a test sees only what the search itself lets through
        private static FindingFilter Searching(string text)
        {
            return FindingFilter.Default with { State = null, Search = text };
        }

        private static Finding SeenOn(Finding finding, DateTime lastSeen)
        {
            finding.LastSeenUtc = lastSeen;
            return finding;
        }

        private static Finding OfType(Finding finding, ScannerType type)
        {
            finding.ScannerType = type;
            return finding;
        }

        private static Finding WithPath(Finding finding, string path)
        {
            finding.FilePath = path;
            return finding;
        }

        // One finding in each state at Now, all High and seen together, so the ids give the order (highest first):
        //   1 Open, 2 expired a day ago and 3 expired exactly now (both Open as the page shows them),
        //   4 Suppressed until tomorrow and 5 Suppressed with no date, and 6 Resolved
        private static void InsertOneOfEachState(SqliteTestDatabase database)
        {
            SampleFindings.Insert(
                database,
                SampleFindings.Make(1, 4),
                FalsePositive(2, until: Now.AddDays(-1)),
                FalsePositive(3, until: Now),
                FalsePositive(4, until: Now.AddDays(1)),
                FalsePositive(5, until: null),
                SampleFindings.Make(6, 4, Severity.High, FindingStatus.Resolved));
        }

        // The database refuses a Suppressed row with no reason (Issue 5 design, decision 7)
        private static Finding FalsePositive(int id, DateTime? until)
        {
            Finding finding = SampleFindings.Make(id, repositoryId: 4, Severity.High, FindingStatus.Suppressed);
            finding.SuppressedUntilUtc = until;
            finding.SuppressionReason = "Only runs against the test database";
            return finding;
        }

        // Five findings in ProblemApp, ids 1 to 5, listed in the order 5, 4, 3, 2, 1: the only Critical, then the two Highs
        // with 4 seen after 3, then the Medium, then the Low
        private static void InsertFiveFindings(SqliteTestDatabase database)
        {
            SampleFindings.Insert(
                database,
                SeenOn(SampleFindings.Make(1, 4, Severity.Low), new DateTime(2026, 10, 14, 2, 0, 0)),
                SeenOn(SampleFindings.Make(2, 4, Severity.Medium), new DateTime(2026, 10, 14, 2, 0, 0)),
                SeenOn(SampleFindings.Make(3, 4, Severity.High), new DateTime(2026, 10, 13, 2, 0, 0)),
                SeenOn(SampleFindings.Make(4, 4, Severity.High), new DateTime(2026, 10, 14, 2, 0, 0)),
                SeenOn(SampleFindings.Make(5, 4, Severity.Critical), new DateTime(2026, 10, 12, 2, 0, 0)));
        }

        // Five findings, each matching one search by something only it holds (ids 1 to 5):
        //   1 the path (Invoice), 2 the message (unreachable), 3 the package and its advisory (Newtonsoft.Json, 5crp),
        //   4 a CP006 whose own text never says "catch", 5 a CP004 whose own text never says "weak"
        private static void InsertSearchRows(SqliteTestDatabase database)
        {
            Finding byPath = SampleFindings.Make(1, 4);
            byPath.FilePath = "src/Billing/Invoice.cs";

            Finding byMessage = SampleFindings.Make(2, 4);
            byMessage.FilePath = "src/a.cs";
            byMessage.Message = "The token endpoint is unreachable";

            Finding byPackage = SampleFindings.Make(3, 4, Severity.Critical);
            byPackage.ScannerType = ScannerType.Package;
            byPackage.RuleId = "PKG001";
            byPackage.FilePath = "src/Api/Api.csproj";
            byPackage.LineNumber = null;
            byPackage.Message = "A known vulnerability was found";
            byPackage.PackageName = "Newtonsoft.Json";
            byPackage.PackageVersion = "12.0.3";
            byPackage.AdvisoryUrl = "https://github.com/advisories/GHSA-5crp-9r3c-p9vr";

            Finding byRuleTitleCatch = SampleFindings.Make(4, 4, Severity.Low);
            byRuleTitleCatch.RuleId = "CP006";
            byRuleTitleCatch.FilePath = "src/Errors.cs";
            byRuleTitleCatch.Message = "Errors are hidden";

            Finding byRuleTitleWeak = SampleFindings.Make(5, 4, Severity.Medium);
            byRuleTitleWeak.RuleId = "CP004";
            byRuleTitleWeak.FilePath = "src/Checksums.cs";
            byRuleTitleWeak.Message = "Use SHA-256 or stronger";

            SampleFindings.Insert(database, byPath, byMessage, byPackage, byRuleTitleCatch, byRuleTitleWeak);
        }

        private static void InsertRepositories(SqliteTestDatabase database)
        {
            foreach (Repository row in SampleRepositories.Rows)
            {
                // Written as RepoScanner writes them: the app itself never saves (Issue 1 design, decision 8). EF Core
                // keeps a Guid on SQLite as upper-case text.
                database.Execute(string.Format(CultureInfo.InvariantCulture,
                    "INSERT INTO Repositories (Id, AzureDevOpsId, ProjectName, Name, DefaultBranch) VALUES ({0}, '{1}', '{2}', '{3}', '{4}')",
                    row.Id, row.AzureDevOpsId.ToString().ToUpperInvariant(), row.ProjectName, row.Name, row.DefaultBranch));
            }
        }
    }
}
