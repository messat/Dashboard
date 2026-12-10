using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Dashboard.Components.Pages;
using Dashboard.Components.Shared;
using Dashboard.Data;
using Dashboard.Tests.Data;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Microsoft.FluentUI.AspNetCore.Components;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The Findings page (#126): its states, each column, the filters and the URL that holds them, the paging and the re-read
    // every 10 seconds on a fake clock (Issue 5 design, decisions 14 to 21, 23 to 33; Issue 5 plan, Review Focus 1). As
    // Scan activity's, the page takes its filters from the query string, which bUnit supplies only from the address it
    // navigated to, so each test opens the page at an address, as the nav or a link would. The eighth column holds the row's
    // button, Mark false positive on an Open row and Reopen on a Suppressed or Resolved one, and the toasts' Undo (decisions
    // 22, 45 and 47).
    [TestFixture]
    public class FindingsTests
    {
        // One day after the sample finding's last scan, so it was last seen "1 d ago"
        private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);

        private const string ReadFailedText = "Can't read the scan database right now. The error is in the log. Trying again every 10 seconds.";

        // The last column's header is for screen readers only: its buttons say what they do (decision 15)
        private static readonly string[] Columns = { "Severity", "Finding", "Repository", "Location", "First seen", "Last seen", "Status", "Actions" };

        [Test]
        public void Render_ShowsTheHeaderAndFilters()
        {
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(1, SampleFindings.Row(40, 4))), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Find("h1").TextContent, Is.EqualTo("Findings"));
                    Assert.That(page.Find(".subtitle").TextContent, Is.EqualTo("Triage what the scanner found. Filters live in the URL, so any view here can be shared as a link."));
                    Assert.That(page.Find("fluent-dropdown").GetAttribute("aria-label"), Is.EqualTo("Repository"));
                    // Fluent names the dropdown's own button from the placeholder when there is no field label
                    Assert.That(page.Find("fluent-dropdown").GetAttribute("placeholder"), Is.EqualTo("Repository"));
                    Assert.That(Options(page), Is.EqualTo(new[]
                    {
                        "All repositories",
                        "DynamicsWorkbench · Kudos Wall",
                        "Kudos-Wall · Kudos Wall",
                        "Power Platform ALM · Kudos Wall",
                        "ProblemApp · Kudos Wall",
                        "victim-repo · Kudos Wall · 36c582af",
                        "victim-repo · Kudos Wall · a94e21f6"
                    }));
                    Assert.That(SelectedOption(page), Is.EqualTo("All repositories"));

                    Assert.That(page.Find(".severity-chips").GetAttribute("role"), Is.EqualTo("group"));
                    Assert.That(page.Find(".severity-chips").GetAttribute("aria-label"), Is.EqualTo("Severity"));
                    Assert.That(SeverityChips(page).Select(TextOf), Is.EqualTo(new[] { "Critical", "High", "Medium", "Low" }));
                    Assert.That(SeverityChips(page).Select(chip => chip.QuerySelector(".dot")?.ClassName), Is.EqualTo(new[] { "dot severity-critical", "dot severity-high", "dot severity-medium", "dot severity-low" }));
                    Assert.That(Pressed(SeverityChips(page)), Is.Empty);

                    Assert.That(page.Find(".type-chips").GetAttribute("role"), Is.EqualTo("group"));
                    Assert.That(page.Find(".type-chips").GetAttribute("aria-label"), Is.EqualTo("Type"));
                    Assert.That(TypeChips(page).Select(TextOf), Is.EqualTo(new[] { "Secret", "Package", "Code pattern" }));
                    Assert.That(Pressed(TypeChips(page)), Is.Empty);

                    Assert.That(page.Find(".status-buttons").GetAttribute("role"), Is.EqualTo("group"));
                    Assert.That(page.Find(".status-buttons").GetAttribute("aria-label"), Is.EqualTo("Status"));
                    Assert.That(StatusButtons(page).Select(TextOf), Is.EqualTo(new[] { "Open", "Suppressed", "Resolved", "All" }));
                    Assert.That(Pressed(StatusButtons(page)), Is.EqualTo(new[] { "Open" }));

                    Assert.That(page.Find("fluent-text-input").GetAttribute("aria-label"), Is.EqualTo("Search file path or rule name"));
                    Assert.That(page.Find("fluent-text-input").GetAttribute("placeholder"), Is.EqualTo("Search file path or rule name"));
                    // The search is capped at 200 characters, as the URL's is (decision 26)
                    Assert.That(page.Find("fluent-text-input").GetAttribute("maxlength"), Is.EqualTo("200"));
                    Assert.That(page.FindAll(".toolbar a"), Is.Empty, "Clear filters is shown at the defaults");
                }
            }
        }

        // FindingsLoading.dc.html: the header row stays, with six skeleton rows under it, the filters disabled and no data
        // (decision 31)
        [Test]
        public void Render_WhileReading_ShowsTheSkeletonGrid()
        {
            TaskCompletionSource<FindingPage> read = new TaskCompletionSource<FindingPage>();
            using (BunitContext context = PageContext(new FakeFindingQueries(() => read.Task), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = Open(context, "/findings");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Find(".count").TextContent, Is.EqualTo("Reading the scan database"));
                    Assert.That(page.FindAll("thead th").Select(TextOf), Is.EqualTo(Columns));
                    Assert.That(Rows(page), Has.Count.EqualTo(6));
                    Assert.That(Rows(page), Has.All.Matches<IElement>(row => row.QuerySelectorAll("td").Length == 8
                        && row.QuerySelectorAll("td").All(cell => cell.QuerySelector(".fluent-skeleton") is not null && TextOf(cell).Length == 0)));
                    Assert.That(page.FindAll("fluent-badge, a, .name"), Is.Empty);
                    Assert.That(page.Find(".grid").GetAttribute("aria-busy"), Is.EqualTo("true"));
                    Assert.That(page.Find("fluent-dropdown").HasAttribute("disabled"), Is.True);
                    Assert.That(SeverityChips(page).Concat(TypeChips(page)).Concat(StatusButtons(page)), Has.All.Matches<IElement>(chip => chip.HasAttribute("disabled")));
                    Assert.That(page.Find("fluent-text-input").HasAttribute("disabled"), Is.True);
                }

                read.SetResult(SampleFindings.PageOf(0));
            }
        }

        // The count is a line of its own under the toolbar, as Findings.dc.html draws it, and not the toolbar's last item, where
        // it ended up at the end of a wrapped row: directly after the page header, before the bars and the grid, in every state
        // that has one (decision 28)
        [Test]
        public void Render_PutsTheCountOnItsOwnLineUnderTheToolbar()
        {
            TaskCompletionSource<FindingPage> read = new TaskCompletionSource<FindingPage>();
            using (BunitContext context = PageContext(new FakeFindingQueries(() => read.Task), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = Open(context, "/findings");

                IElement whileReading = page.Find(".page-header + .count");
                string readingText = whileReading.TextContent;
                IElement? readingInToolbar = page.Find(".toolbar").QuerySelector(".count");
                IElement? readingNext = whileReading.NextElementSibling;

                read.SetResult(new FindingPage(Rows(3), 3, 41));
                page.WaitForState(() => Rows(page).Count == 3 && page.FindAll(".fluent-skeleton").Count == 0);

                IElement afterRead = page.Find(".page-header + .count");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(readingText, Is.EqualTo("Reading the scan database"));
                    Assert.That(readingInToolbar, Is.Null);
                    Assert.That(readingNext?.ClassName, Does.StartWith("grid"));
                    Assert.That(afterRead.TextContent, Is.EqualTo("3 findings, filtered from 41"));
                    Assert.That(page.Find(".toolbar").QuerySelector(".count"), Is.Null);
                    Assert.That(afterRead.NextElementSibling?.ClassName, Does.StartWith("grid"));
                    Assert.That(page.FindAll(".count"), Has.Count.EqualTo(1));
                }
            }
        }

        // With the error bar shown, the count still comes first, above the bar (a re-read that failed keeps its rows); and when
        // the first read failed there is no count (decision 28)
        [Test]
        public void Render_WithTheErrorBar_KeepsTheCountAboveIt()
        {
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(new FindingPage(Rows(3), 3, 3)),
                () => throw new InvalidOperationException("The database went away"));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 3);

                clock.Advance(Findings.ReReadInterval);
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Find(".page-header + .count").TextContent, Is.EqualTo("3 findings"));
                    Assert.That(page.Find(".page-header + .count").NextElementSibling?.ClassName, Is.EqualTo("bars"));
                }
            }
        }

        // FindingsEmpty.dc.html: no findings at all, or none open with the default filters (decision 32). The number is the
        // repository list's, and the two status words link to their own status.
        [TestCase(1, 0, "1 scanned repository", "0 findings")]
        [TestCase(1, 5, "1 scanned repository", "0 findings, filtered from 5")]
        [TestCase(7, 57, "7 scanned repositories", "0 findings, filtered from 57")]
        public void Render_WithNoOpenFindings_SaysSo(int repositories, int total, string scanned, string count)
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(new FindingPage(Array.Empty<FindingRow>(), 0, total));
            queries.Repositories = RepositoryOptions(repositories);
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = Open(context, "/findings");

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(page.Find(".panel h2").TextContent, Is.EqualTo("No open findings"));
                        Assert.That(TextOf(page.Find(".panel p")), Is.EqualTo($"Nothing is open across the {scanned}. Anything the next scan finds appears here; Suppressed and Resolved findings are kept under their own status."));
                        Assert.That(page.FindAll(".panel a").Select(link => (TextOf(link), link.GetAttribute("href"))), Is.EqualTo(new[]
                        {
                            ("Suppressed", "/findings?status=Suppressed"),
                            ("Resolved", "/findings?status=Resolved")
                        }));
                        Assert.That(page.FindAll(".panel svg"), Is.Not.Empty);
                        Assert.That(page.FindAll("table"), Is.Empty);
                        Assert.That(page.Find(".count").TextContent, Is.EqualTo(count));
                        Assert.That(page.Find("fluent-dropdown").HasAttribute("disabled"), Is.False);
                    }
                });
            }
        }

        // No findings at all, whatever the filters: nothing is "filtered out" of an empty database, as Scan activity's "No
        // scans yet" (decision 32)
        [Test]
        public void Render_FilteredWithNoFindingsAtAll_SaysNoOpenFindings()
        {
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(0)), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = Open(context, "/findings?severity=Critical&status=Resolved");

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(page.Find(".panel h2").TextContent, Is.EqualTo("No open findings"));
                        Assert.That(page.Find(".count").TextContent, Is.EqualTo("0 findings"));
                    }
                });
            }
        }

        // FindingsEmptyFiltered.dc.html: findings exist but none match, so the page says so, with the way back (decision 32)
        [Test]
        public void Render_WhenNoneMatch_SaysSoWithClearFilters()
        {
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(new FindingPage(Array.Empty<FindingRow>(), 0, 41)), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = Open(context, "/findings?severity=Critical");

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(page.Find(".panel h2").TextContent, Is.EqualTo("No findings match these filters"));
                        Assert.That(page.Find(".panel a").TextContent, Is.EqualTo("Clear filters"));
                        Assert.That(page.Find(".panel a").GetAttribute("href"), Is.EqualTo("/findings"));
                        Assert.That(page.FindAll(".panel a"), Has.Count.EqualTo(1));
                        Assert.That(TextOf(page), Does.Not.Contain("No open findings"));
                        Assert.That(page.FindAll("table"), Is.Empty);
                        Assert.That(page.Find(".count").TextContent, Is.EqualTo("0 findings, filtered from 41"));
                    }
                });
            }
        }

        // Open with nothing else set is the default, so an Open view with none open is "No open findings", and any other
        // view with none matching is "No findings match": here the same empty answer under each (decision 32)
        [TestCase("/findings?status=Suppressed", "No findings match these filters")]
        [TestCase("/findings?status=All", "No findings match these filters")]
        [TestCase("/findings?q=appsettings", "No findings match these filters")]
        [TestCase("/findings?repo=3", "No findings match these filters")]
        [TestCase("/findings?type=Secret", "No findings match these filters")]
        [TestCase("/findings?status=Open", "No open findings")]
        [TestCase("/findings?status=Nope", "No open findings")]
        public void Render_WithNoMatches_ChoosesTheEmptyStateByTheFilters(string address, string heading)
        {
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(new FindingPage(Array.Empty<FindingRow>(), 0, 41)), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = Open(context, address);

                page.WaitForAssertion(() => Assert.That(page.Find(".panel h2").TextContent, Is.EqualTo(heading)));
            }
        }

        [Test]
        public void Render_WhenTheReadFails_ShowsTheErrorAndLogsOnce()
        {
            InvalidOperationException failure = new InvalidOperationException("The database went away");
            using (BunitContext context = PageContext(new FakeFindingQueries(() => throw failure), out _, out FakeLogger<Findings> logger, out _))
            {
                IRenderedComponent<Findings> page = Open(context, "/findings");

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(page.Find("fluent-message-bar")), Does.Contain(ReadFailedText));
                        Assert.That(page.Find("fluent-message-bar").GetAttribute("intent"), Is.EqualTo("error"));
                        Assert.That(page.FindAll("table"), Is.Empty);
                        Assert.That(page.FindAll(".count"), Is.Empty);
                        Assert.That(logger.Collector.Count, Is.EqualTo(1));
                        Assert.That(logger.LatestRecord.Level, Is.EqualTo(LogLevel.Error));
                        Assert.That(logger.LatestRecord.Message, Is.EqualTo("Could not read the scan database for the Findings page"));
                        Assert.That(logger.LatestRecord.Exception, Is.SameAs(failure));
                    }
                });
            }
        }

        // The repository list is part of each read, so its failure is the read's (decision 33)
        [Test]
        public void Render_WhenTheRepositoryListFails_ShowsTheError()
        {
            InvalidOperationException failure = new InvalidOperationException("The database went away");
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(1, SampleFindings.Row(40, 4)));
            queries.RepositoriesFailure = failure;
            using (BunitContext context = PageContext(queries, out _, out FakeLogger<Findings> logger, out _))
            {
                IRenderedComponent<Findings> page = Open(context, "/findings");

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(page.Find("fluent-message-bar")), Does.Contain(ReadFailedText));
                        Assert.That(page.FindAll("table"), Is.Empty);
                        Assert.That(queries.ListCalls, Is.Zero);
                        Assert.That(logger.Collector.Count, Is.EqualTo(1));
                        Assert.That(logger.LatestRecord.Exception, Is.SameAs(failure));
                    }
                });
            }
        }

        // Times come back from SQL Server with DateTimeKind.Unspecified, as these do (decisions 19 and 20)
        [Test]
        public void Render_ShowsEachColumn()
        {
            FindingRow row = SampleFindings.Row(40, 3);
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(41, row)), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);

                IElement[] cells = Rows(page).Single().QuerySelectorAll("td").ToArray();
                IElement link = cells[1].QuerySelector("a")!;
                IElement name = cells[2].QuerySelector(".name")!;
                IElement location = cells[3].QuerySelector("span.location")!;
                IElement first = cells[4].QuerySelector(".time")!;
                IElement last = cells[5].QuerySelector(".time")!;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.FindAll("thead th").Select(TextOf), Is.EqualTo(Columns));
                    Assert.That(cells, Has.Length.EqualTo(8));

                    Assert.That(TextOf(cells[0].QuerySelector("fluent-badge")!), Is.EqualTo("High"));
                    Assert.That(cells[0].QuerySelector("fluent-badge")?.ClassName, Is.EqualTo("severity-high"));

                    Assert.That(link.GetAttribute("href"), Is.EqualTo("/findings/40"));
                    Assert.That(TextOf(link), Is.EqualTo("SQL built from strings"));
                    Assert.That(link.QuerySelector("[role='img']")?.GetAttribute("aria-label"), Is.EqualTo("Code pattern"));

                    Assert.That(name.TextContent, Is.EqualTo("Kudos-Wall"));
                    Assert.That(cells[2].QuerySelector(".project")?.TextContent, Is.EqualTo("Kudos Wall"));
                    Assert.That(TooltipOf(page, name), Is.EqualTo("Azure DevOps ID 7404a173-665e-4ed1-847b-2bc04757ec6d"));

                    Assert.That(location.QuerySelector("bdi")?.TextContent, Is.EqualTo("Data/UserRepository.cs:12"));
                    Assert.That(TooltipOf(page, location), Is.EqualTo("Data/UserRepository.cs:12"));

                    Assert.That(first.TextContent, Is.EqualTo("12 Oct"));
                    Assert.That(TooltipOf(page, first), Is.EqualTo("2026-10-12 02:00 UTC"));
                    Assert.That(last.TextContent, Is.EqualTo("1 d ago"));
                    Assert.That(TooltipOf(page, last), Is.EqualTo("2026-10-14 02:00 UTC"));

                    Assert.That(TextOf(cells[6].QuerySelector("fluent-badge")!), Is.EqualTo("Open"));
                    Assert.That(cells[6].QuerySelector("fluent-badge")?.ClassName, Is.EqualTo("finding-open"));
                }
            }
        }

        // Every severity has its own badge, worst first as the query orders them
        [Test]
        public void Render_ShowsEachSeveritysBadge()
        {
            FindingRow[] rows =
            {
                SampleFindings.Row(4, 4, Severity.Critical),
                SampleFindings.Row(3, 4, Severity.High),
                SampleFindings.Row(2, 4, Severity.Medium),
                SampleFindings.Row(1, 4, Severity.Low)
            };
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(4, rows)), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 4);

                IElement[] badges = Rows(page).Select(row => row.QuerySelectorAll("td")[0].QuerySelector("fluent-badge")!).ToArray();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(badges.Select(TextOf), Is.EqualTo(new[] { "Critical", "High", "Medium", "Low" }));
                    Assert.That(badges.Select(badge => badge.ClassName), Is.EqualTo(new[] { "severity-critical", "severity-high", "severity-medium", "severity-low" }));
                }
            }
        }

        // A secret and a package get their own icon and label; the location of a package finding is its project file, with
        // no line (decisions 17 and 19)
        [Test]
        public void Render_ASecretAndAPackage_HaveTheirOwnIconAndLocation()
        {
            FindingRow secret = SampleFindings.Row(2, 4, Severity.Critical) with
            {
                ScannerType = ScannerType.Secret,
                RuleId = "SEC001",
                FilePath = "src/Victim.App/appsettings.json",
                LineNumber = 14
            };
            FindingRow package = SampleFindings.Row(1, 4, Severity.High) with
            {
                ScannerType = ScannerType.Package,
                RuleId = "PKG002",
                FilePath = "src/Victim.App/Victim.App.csproj",
                LineNumber = null,
                PackageName = "Newtonsoft.Json",
                PackageVersion = "12.0.1"
            };
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(2, secret, package)), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 2);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Rows(page).Select(row => row.QuerySelector("a [role='img']")!.GetAttribute("aria-label")), Is.EqualTo(new[] { "Secret", "Package" }));
                    Assert.That(Rows(page).Select(row => TextOf(row.QuerySelector("a")!)), Is.EqualTo(new[] { "Private key", "Newtonsoft.Json 12.0.1 · Deprecated package" }));
                    Assert.That(Rows(page).Select(row => row.QuerySelector("span.location")!.TextContent), Is.EqualTo(new[] { "src/Victim.App/appsettings.json:14", "src/Victim.App/Victim.App.csproj" }));
                }
            }
        }

        // A package finding is named by its package and version, then the advisory's ID, the part after the dot muted
        // (decision 14)
        [Test]
        public void Render_APackageRow_NamesThePackageAndAdvisory()
        {
            FindingRow vulnerable = SampleFindings.Row(41, 3, Severity.Critical) with
            {
                ScannerType = ScannerType.Package,
                RuleId = "PKG001",
                FilePath = "src/Victim.App/Victim.App.csproj",
                LineNumber = null,
                PackageName = "System.Text.Json",
                PackageVersion = "8.0.3",
                AdvisoryUrl = "https://github.com/advisories/GHSA-hh2w-p6rv-4g7w"
            };
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(1, vulnerable)), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);

                IElement link = Rows(page).Single().QuerySelector("a")!;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(link), Is.EqualTo("System.Text.Json 8.0.3 · GHSA-hh2w-p6rv-4g7w"));
                    Assert.That(TextOf(link.QuerySelector(".finding-detail")!), Is.EqualTo("· GHSA-hh2w-p6rv-4g7w"));
                    Assert.That(link.GetAttribute("href"), Is.EqualTo("/findings/41"));
                }
            }
        }

        // RepoScanner writes one finding per advisory, so a package version with two has two rows that only the advisory
        // tells apart (decision 14)
        [Test]
        public void Render_TwoAdvisoriesOnOneVersion_AreToldApart()
        {
            FindingRow first = SampleFindings.Row(42, 3, Severity.High) with
            {
                ScannerType = ScannerType.Package,
                RuleId = "PKG001",
                FilePath = "src/Victim.App/Victim.App.csproj",
                LineNumber = null,
                PackageName = "System.Text.Json",
                PackageVersion = "8.0.3",
                AdvisoryUrl = "https://github.com/advisories/GHSA-hh2w-p6rv-4g7w"
            };
            FindingRow second = first with { Id = 41, AdvisoryUrl = "https://github.com/advisories/GHSA-8g4q-xg66-9fp4" };
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(2, first, second)), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 2);

                Assert.That(Rows(page).Select(row => TextOf(row.QuerySelector("a")!)), Is.EqualTo(new[]
                {
                    "System.Text.Json 8.0.3 · GHSA-hh2w-p6rv-4g7w",
                    "System.Text.Json 8.0.3 · GHSA-8g4q-xg66-9fp4"
                }));
            }
        }

        // A false positive whose date has passed is Open (decision 9): the row says Open, whatever date it still holds
        [Test]
        public void Render_AnExpiredFalsePositive_ShowsOpen()
        {
            FindingRow expired = SampleFindings.Row(40, 3) with { SuppressedUntilUtc = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Unspecified) };
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(1, expired)), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);

                IElement badge = Rows(page).Single().QuerySelectorAll("td")[6].QuerySelector("fluent-badge")!;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(badge), Is.EqualTo("Open"));
                    Assert.That(badge.ClassName, Is.EqualTo("finding-open"));
                }
            }
        }

        // The other two states, and a Suppressed one with and without its date (decision 21)
        [Test]
        public void Render_SuppressedAndResolvedRows_ShowTheirStatus()
        {
            FindingRow[] rows =
            {
                SampleFindings.Row(4, 4, Severity.High, FindingState.Suppressed) with { SuppressedUntilUtc = new DateTime(2026, 11, 12, 0, 0, 0, DateTimeKind.Unspecified) },
                SampleFindings.Row(3, 4, Severity.High, FindingState.Suppressed),
                SampleFindings.Row(2, 4, Severity.High, FindingState.Resolved)
            };
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(3, rows)), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 3);

                IElement[] badges = Rows(page).Select(row => row.QuerySelectorAll("td")[6].QuerySelector("fluent-badge")!).ToArray();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(badges.Select(TextOf), Is.EqualTo(new[] { "Suppressed · until 12 Nov", "Suppressed", "Resolved" }));
                    Assert.That(badges.Select(badge => badge.ClassName), Is.EqualTo(new[] { "finding-suppressed", "finding-suppressed", "finding-resolved" }));
                }
            }
        }

        // The project alone cannot tell the two victim-repo rows in Kudos Wall apart, so their ids' first 8 characters follow
        // it (decision 18)
        [Test]
        public void Render_TwinRepositories_ShowTheIdsStart()
        {
            FindingPage findings = SampleFindings.PageOf(3, SampleFindings.Row(13, 1), SampleFindings.Row(12, 6), SampleFindings.Row(11, 4));
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(findings), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 3);

                IReadOnlyDictionary<string, string> projectLines = ProjectLines(page);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(projectLines["Azure DevOps ID 36c582af-93e3-1074-ddb1-59e2d924a496"], Is.EqualTo("Kudos Wall · 36c582af"));
                    Assert.That(projectLines["Azure DevOps ID a94e21f6-edd0-4fa7-be1e-100495de6249"], Is.EqualTo("Kudos Wall · a94e21f6"));
                    Assert.That(projectLines["Azure DevOps ID a10aaa4b-2a48-403e-81dd-8724f07b3f85"], Is.EqualTo("Kudos Wall"));
                }
            }
        }

        // The twins come from the repository list, not from the page of findings, so the rule holds when the other twin has
        // no finding here (decision 18)
        [Test]
        public void Render_ATwinWhoseOtherHasNoFindingHere_StillShowsTheIdsStart()
        {
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(1, SampleFindings.Row(13, 1))), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);

                Assert.That(ProjectLines(page)["Azure DevOps ID a94e21f6-edd0-4fa7-be1e-100495de6249"], Is.EqualTo("Kudos Wall · a94e21f6"));
            }
        }

        // First seen is a date, and it carries the year when it is not this year's (decision 20)
        [Test]
        public void Render_FirstSeenInAnotherYear_ShowsTheYear()
        {
            FindingRow old = SampleFindings.Row(40, 3) with { FirstSeenUtc = new DateTime(2025, 9, 24, 2, 3, 0, DateTimeKind.Unspecified) };
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(1, old)), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);

                IElement first = Rows(page).Single().QuerySelectorAll("td")[4].QuerySelector(".time")!;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(first.TextContent, Is.EqualTo("24 Sep 2025"));
                    Assert.That(TooltipOf(page, first), Is.EqualTo("2025-09-24 02:03 UTC"));
                }
            }
        }

        // A click anywhere on a row opens the finding (decision 23)
        [Test]
        public void RowClick_OpensTheFinding()
        {
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(2, SampleFindings.Row(41, 3), SampleFindings.Row(40, 3))), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 2);

                Rows(page)[1].Click();

                Assert.That(context.Services.GetRequiredService<NavigationManager>().Uri, Is.EqualTo("http://localhost/findings/40"));
            }
        }

        // The Finding cell's link leaves the row's click to the browser: a click on it must not also run the row's, which would
        // open the finding in this tab as well as in the new one a Ctrl-click opens (decision 23)
        [Test]
        public void FindingLink_Click_DoesNotAlsoRunTheRowsClick()
        {
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(1, SampleFindings.Row(40, 3))), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);
                string before = context.Services.GetRequiredService<NavigationManager>().Uri;

                Rows(page).Single().QuerySelector("a")!.Click();

                Assert.That(context.Services.GetRequiredService<NavigationManager>().Uri, Is.EqualTo(before));
            }
        }

        // Enter, or the keypad's Enter, on the focused Finding link: the browser follows the link, and Fluent's row hears the same
        // key, which it takes as a click on the row, so plain Enter opened the finding twice, and Ctrl or Shift with Enter opened
        // it in a new tab and moved this one too. The key stops at the link, so the row adds no navigation, and the link is left a
        // plain link for the browser to follow, its address the finding's and neither its click nor its key prevented (decision 23).
        [TestCase("Enter")]
        [TestCase("NumpadEnter")]
        public void FindingLink_Enter_IsTheLinksAndDoesNotRunTheRowsClick(string code)
        {
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(1, SampleFindings.Row(40, 3))), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);
                BunitNavigationManager navigation = context.Services.GetRequiredService<BunitNavigationManager>();
                int navigations = navigation.History.Count;

                FindingLink(page).KeyDown(new KeyboardEventArgs { Key = "Enter", Code = code });
                // The browser clicks a focused link when Enter goes down on it, and follows it itself
                FindingLink(page).Click();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(navigation.History, Has.Count.EqualTo(navigations), "The row's click added a navigation");
                    Assert.That(FindingLink(page).GetAttribute("href"), Is.EqualTo("/findings/40"));
                    Assert.That(LinkDefaultsPrevented(FindingLink(page)), Is.Empty);
                }
            }
        }

        // The loading grid's placeholder rows are not findings, so clicking one opens nothing
        [Test]
        public void RowClick_OnAPlaceholderRow_OpensNothing()
        {
            TaskCompletionSource<FindingPage> read = new TaskCompletionSource<FindingPage>();
            using (BunitContext context = PageContext(new FakeFindingQueries(() => read.Task), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = Open(context, "/findings");
                string before = context.Services.GetRequiredService<NavigationManager>().Uri;

                Rows(page)[0].Click();

                Assert.That(context.Services.GetRequiredService<NavigationManager>().Uri, Is.EqualTo(before));
                read.SetResult(SampleFindings.PageOf(0));
            }
        }

        // Components.dc.html: an outline Mark false positive button on each Open row, an expired false positive among them, in
        // the column whose header is for screen readers only. The other rows have Reopen instead (decisions 9, 15 and 22).
        [Test]
        public void Render_OpenRows_HaveTheMarkFalsePositiveButton()
        {
            FindingRow[] rows =
            {
                SampleFindings.Row(43, 4),
                SampleFindings.Row(42, 4) with { SuppressedUntilUtc = new DateTime(2026, 10, 10, 0, 0, 0, DateTimeKind.Unspecified) },
                SampleFindings.Row(41, 4, Severity.High, FindingState.Suppressed),
                SampleFindings.Row(40, 4, Severity.High, FindingState.Resolved)
            };
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(4, rows)), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 4);

                IElement header = page.FindAll("thead th")[7];
                IReadOnlyList<IElement?> buttons = Rows(page).Select(row => row.QuerySelectorAll("td")[7].QuerySelector("fluent-button")).ToList();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(header.QuerySelector(".visually-hidden")?.TextContent, Is.EqualTo("Actions"));
                    Assert.That(buttons.Take(2).Select(button => button is null ? null : TextOf(button)), Is.EqualTo(new[] { "Mark false positive", "Mark false positive" }));
                    Assert.That(buttons.Take(2).Select(button => button?.GetAttribute("appearance")), Is.EqualTo(new[] { "outline", "outline" }));
                }
            }
        }

        // Components.dc.html: the same outline button on a Suppressed or Resolved row says Reopen, and each row has one button, so
        // no row's Actions cell is empty (decisions 22 and 45)
        [Test]
        public void Render_SuppressedAndResolvedRows_HaveReopen()
        {
            FindingRow[] rows =
            {
                SampleFindings.Row(42, 4),
                SampleFindings.Row(41, 4, Severity.High, FindingState.Suppressed),
                SampleFindings.Row(40, 4, Severity.High, FindingState.Resolved)
            };
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(3, rows)), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 3);

                IReadOnlyList<IElement> buttons = Rows(page).Select(row => row.QuerySelectorAll("td")[7].QuerySelectorAll("fluent-button").Single()).ToList();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(buttons.Select(TextOf), Is.EqualTo(new[] { "Mark false positive", "Reopen", "Reopen" }));
                    Assert.That(buttons.Select(button => button.GetAttribute("appearance")), Is.EqualTo(new[] { "outline", "outline", "outline" }));
                    Assert.That(buttons.Select(button => button.HasAttribute("disabled")), Has.All.False);
                }
            }
        }

        // The button opens the dialog for its own row's finding, named with its repository and project line as the Repository
        // cell names them, here a twin's; and its click stops there, as the row it sits in would open the finding's page
        // (decisions 18, 22 and 39)
        [Test]
        public void Button_Click_OpensTheDialogAndNotTheRow()
        {
            FakeFindingTriage triage = new FakeFindingTriage();
            FindingPage findings = SampleFindings.PageOf(2, SampleFindings.Row(41, 1), SampleFindings.Row(40, 4));
            using (BunitContext context = TriageContext(FakeFindingQueries.Returning(findings), triage, new FakeNotificationService()))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 2);
                string before = context.Services.GetRequiredService<NavigationManager>().Uri;

                MarkButton(page, 0)!.Click();
                page.WaitForState(() => MarkFalsePositiveDialogDriver.IsOpen(page));
                string address = context.Services.GetRequiredService<NavigationManager>().Uri;
                string subtitle = MarkFalsePositiveDialogDriver.Subtitle(page);
                MarkFalsePositiveDialogDriver.ConfirmWith(page, "Only runs against the test database");
                page.WaitForState(() => !MarkFalsePositiveDialogDriver.IsOpen(page));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(address, Is.EqualTo(before));
                    Assert.That(subtitle, Is.EqualTo("SQL built from strings · victim-repo · Kudos Wall · a94e21f6"));
                    Assert.That(triage.Calls.Select(call => call.FindingId), Is.EqualTo(new[] { 41 }));
                }
            }
        }

        // Enter on the focused button: the browser presses the button, and Fluent's row hears the same key, which it takes as a
        // click on the row. The key stops at the button, so the dialog opens over the list and the row's finding is not opened
        // under it (decisions 22 and 23).
        [Test]
        public void Button_Enter_OpensTheDialogAndNotTheRow()
        {
            FindingPage findings = SampleFindings.PageOf(2, SampleFindings.Row(41, 1), SampleFindings.Row(40, 4));
            using (BunitContext context = TriageContext(FakeFindingQueries.Returning(findings), new FakeFindingTriage(), new FakeNotificationService()))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 2);
                string before = context.Services.GetRequiredService<NavigationManager>().Uri;

                MarkButton(page, 0)!.KeyDown(new KeyboardEventArgs { Key = "Enter", Code = "Enter" });
                // The browser presses a focused button when Enter goes down on it
                MarkButton(page, 0)!.Click();
                page.WaitForState(() => MarkFalsePositiveDialogDriver.IsOpen(page));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(context.Services.GetRequiredService<NavigationManager>().Uri, Is.EqualTo(before));
                    Assert.That(MarkFalsePositiveDialogDriver.IsOpen(page), Is.True);
                }
            }
        }

        // Saved: the dialog closes and the page reads again at once, not at the next 10-second re-read, so the row shows its new
        // state in place, with Reopen, and the toast names the finding (decisions 41 and 47)
        [Test]
        public void Dialog_Saved_ReReadsAndShowsTheToast()
        {
            FindingRow open = SampleFindings.Row(40, 4);
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(SampleFindings.PageOf(1, open)),
                () => Task.FromResult(SampleFindings.PageOf(1, open with { State = FindingState.Suppressed })));
            FakeNotificationService notifications = new FakeNotificationService();
            using (BunitContext context = TriageContext(queries, new FakeFindingTriage(), notifications))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 1);

                MarkButton(page, 0)!.Click();
                page.WaitForState(() => MarkFalsePositiveDialogDriver.IsOpen(page));
                MarkFalsePositiveDialogDriver.ConfirmWith(page, "Only runs against the test database");
                page.WaitForState(() => queries.ListCalls == 2 && StatusOf(page, 0) == "Suppressed");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(MarkFalsePositiveDialogDriver.IsOpen(page), Is.False);
                    Assert.That(notifications.SuccessToasts, Is.EqualTo(new[] { "Marked false positive SQL built from strings." }));
                    Assert.That(page.FindAll("fluent-message-bar"), Is.Empty);
                    Assert.That(ReopenButton(page, 0), Is.Not.Null, "The row is Suppressed now, so its button is Reopen");
                }
            }
        }

        // Changed: nothing was saved, so there is no toast; the page reads again at once and says so in a warning bar above the
        // grid, which can be dismissed (decisions 41 and 44)
        [Test]
        public void Dialog_Changed_ShowsTheChangedBar()
        {
            FindingRow open = SampleFindings.Row(40, 4);
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(SampleFindings.PageOf(1, open)),
                () => Task.FromResult(SampleFindings.PageOf(1, open with { State = FindingState.Resolved })));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage { Outcome = TriageOutcome.Changed };
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 1);

                MarkButton(page, 0)!.Click();
                page.WaitForState(() => MarkFalsePositiveDialogDriver.IsOpen(page));
                MarkFalsePositiveDialogDriver.ConfirmWith(page, "Only runs against the test database");
                page.WaitForState(() => queries.ListCalls == 2 && page.FindAll("fluent-message-bar").Count == 1 && StatusOf(page, 0) == "Resolved");

                IElement bar = page.Find("fluent-message-bar");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(bar), Is.EqualTo("This finding changed before your change was saved, so nothing was saved. It now shows its latest state."));
                    Assert.That(bar.GetAttribute("intent"), Is.EqualTo("warning"));
                    Assert.That(bar.QuerySelector("fluent-button"), Is.Not.Null, "The bar cannot be dismissed");
                    Assert.That(page.Markup.IndexOf("fluent-message-bar", StringComparison.Ordinal), Is.LessThan(page.Markup.IndexOf("<table", StringComparison.Ordinal)));
                    Assert.That(notifications.SuccessToasts, Is.Empty);
                }
            }
        }

        // A Changed bar once dismissed comes back for the next change, still one bar; and a save that is saved takes an old one
        // away, since it no longer says what happened last (decisions 41 and 44)
        [Test]
        public void ChangedBar_ComesBackAfterDismissingAndGoesWithASave()
        {
            FakeFindingTriage triage = new FakeFindingTriage { Outcome = TriageOutcome.Changed };
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(2, SampleFindings.Row(41, 4), SampleFindings.Row(40, 4)));
            using (BunitContext context = TriageContext(queries, triage, new FakeNotificationService()))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 2);

                MarkFrom(page, 0);
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);
                page.Find("fluent-message-bar fluent-button").Click();
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 0);
                MarkFrom(page, 1);
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);
                int barsAfterTheSecondChange = page.FindAll("fluent-message-bar").Count;

                triage.Outcome = TriageOutcome.Saved;
                MarkFrom(page, 0);
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 0);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                    Assert.That(barsAfterTheSecondChange, Is.EqualTo(1));
                    Assert.That(triage.Calls.Select(call => call.FindingId), Is.EqualTo(new[] { 41, 40, 41 }));
                }
            }
        }

        // Cancel saves nothing and changes nothing on the page: no read, no bar, no toast (decision 41)
        [Test]
        public void Dialog_Cancelled_ChangesNothing()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(1, SampleFindings.Row(40, 4)));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);

                MarkButton(page, 0)!.Click();
                page.WaitForState(() => MarkFalsePositiveDialogDriver.IsOpen(page));
                MarkFalsePositiveDialogDriver.Dismiss(page, "Cancel");
                page.WaitForState(() => !MarkFalsePositiveDialogDriver.IsOpen(page));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.ListCalls, Is.EqualTo(1));
                    Assert.That(triage.Calls, Is.Empty);
                    Assert.That(notifications.SuccessToasts, Is.Empty);
                    Assert.That(page.FindAll("fluent-message-bar"), Is.Empty);
                }
            }
        }

        // Reopen saves at once, with no dialog, from the state its row shows, and the page reads again so the row shows Open, with
        // the Reopen toast, which names the finding and has no Undo: Reopen is undone by marking the finding again. Its click
        // stops at the button, as the row it sits in would open the finding's page (decisions 22, 41, 45 and 47).
        [TestCase(FindingState.Suppressed)]
        [TestCase(FindingState.Resolved)]
        public void Reopen_Click_SavesAndShowsTheToastAndDoesNotOpenTheRow(FindingState state)
        {
            FindingRow shown = SampleFindings.Row(41, 4, Severity.High, state);
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(SampleFindings.PageOf(1, shown)),
                () => Task.FromResult(SampleFindings.PageOf(1, shown with { State = FindingState.Open })));
            FakeFindingTriage triage = new FakeFindingTriage();
            FakeNotificationService notifications = new FakeNotificationService();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 1);
                string before = context.Services.GetRequiredService<NavigationManager>().Uri;

                ReopenButton(page, 0)!.Click();
                page.WaitForState(() => queries.ListCalls == 2 && StatusOf(page, 0) == "Open");

                ShownToast toast = notifications.Toasts.Single();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(triage.Calls, Is.EqualTo(new[] { new TriageCall("ReopenAsync", 41, null, null, state) }));
                    Assert.That(triage.LastToken.CanBeCanceled, Is.True, "The page's own token, so a page closed mid-save cancels it");
                    Assert.That(toast.Title, Is.EqualTo("Reopened"));
                    Assert.That(toast.Message, Is.EqualTo("SQL built from strings."));
                    Assert.That(toast.ActionLabel, Is.Null);
                    Assert.That(toast.Action, Is.Null);
                    Assert.That(page.FindAll("fluent-message-bar"), Is.Empty);
                    Assert.That(TextOf(MarkButton(page, 0)!), Is.EqualTo("Mark false positive"));
                    Assert.That(context.Services.GetRequiredService<NavigationManager>().Uri, Is.EqualTo(before));
                }
            }
        }

        // Enter on the focused Reopen button, as on Mark false positive: the browser presses the button, and Fluent's row hears the
        // same key, which it takes as a click on the row. The key stops at the button's span, so the row's finding is not opened
        // as well (decisions 22 and 23).
        [Test]
        public void Reopen_Enter_ReopensAndDoesNotOpenTheRow()
        {
            FindingPage findings = SampleFindings.PageOf(1, SampleFindings.Row(41, 4, Severity.High, FindingState.Suppressed));
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(FakeFindingQueries.Returning(findings), triage, new FakeNotificationService()))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 1);
                string before = context.Services.GetRequiredService<NavigationManager>().Uri;

                ReopenButton(page, 0)!.KeyDown(new KeyboardEventArgs { Key = "Enter", Code = "Enter" });
                // The browser presses a focused button when Enter goes down on it
                ReopenButton(page, 0)!.Click();
                page.WaitForState(() => triage.Calls.Count == 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(context.Services.GetRequiredService<NavigationManager>().Uri, Is.EqualTo(before));
                    Assert.That(triage.Calls.Select(call => call.FindingId), Is.EqualTo(new[] { 41 }));
                }
            }
        }

        // Review Focus 4: a button clicked twice quickly. The second Reopen would find the finding already Open and show the
        // "changed" bar after the person's own success, so the button is disabled while its save runs, and one save is made.
        [Test]
        public async Task Reopen_ClickedTwice_ReopensOnce()
        {
            FindingRow shown = SampleFindings.Row(41, 4, Severity.High, FindingState.Suppressed);
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(SampleFindings.PageOf(1, shown)),
                () => Task.FromResult(SampleFindings.PageOf(1, shown with { State = FindingState.Open })));
            FakeFindingTriage triage = new FakeFindingTriage();
            TaskCompletionSource<TriageOutcome> firstSave = triage.Hold();
            FakeNotificationService notifications = new FakeNotificationService();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 1);

                // The first click's save is still running when the second click comes
                ReopenButton(page, 0)!.Click();
                page.WaitForState(() => triage.Calls.Count == 1);
                bool disabledWhileSaving = ReopenButton(page, 0)!.HasAttribute("disabled");
                ReopenButton(page, 0)!.Click();
                await AfterQueuedWorkAsync(context);
                int callsWhileSaving = triage.Calls.Count;

                firstSave.SetResult(TriageOutcome.Saved);
                page.WaitForState(() => queries.ListCalls == 2 && StatusOf(page, 0) == "Open");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(disabledWhileSaving, Is.True);
                    Assert.That(callsWhileSaving, Is.EqualTo(1));
                    Assert.That(triage.Calls, Has.Count.EqualTo(1));
                    Assert.That(page.FindAll("fluent-message-bar"), Is.Empty, "No Changed bar after the person's own success");
                    Assert.That(notifications.SuccessToasts, Is.EqualTo(new[] { "Reopened SQL built from strings." }));
                }
            }
        }

        // Only the button whose save is running is disabled: the other rows' Reopen stay as they were, and the button is
        // enabled again once its save has ended without a change, so a failed save can be tried again (decision 44)
        [Test]
        public async Task Reopen_WhileOneSaves_DisablesOnlyItsOwnButton()
        {
            FindingPage findings = SampleFindings.PageOf(2, SampleFindings.Row(41, 4, Severity.High, FindingState.Suppressed), SampleFindings.Row(40, 4, Severity.High, FindingState.Resolved));
            FakeFindingTriage triage = new FakeFindingTriage { Outcome = TriageOutcome.Failed };
            TaskCompletionSource<TriageOutcome> save = triage.Hold();
            using (BunitContext context = TriageContext(FakeFindingQueries.Returning(findings), triage, new FakeNotificationService()))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 2);

                ReopenButton(page, 0)!.Click();
                page.WaitForState(() => triage.Calls.Count == 1);
                IReadOnlyList<bool> whileSaving = new[] { ReopenButton(page, 0)!.HasAttribute("disabled"), ReopenButton(page, 1)!.HasAttribute("disabled") };

                save.SetResult(TriageOutcome.Failed);
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(whileSaving, Is.EqualTo(new[] { true, false }));
                    Assert.That(ReopenButton(page, 0)!.HasAttribute("disabled"), Is.False);
                }
            }
        }

        // Failed: nothing was saved, so there is no toast and no read; the page says so in an error bar above the grid, which can
        // be dismissed on the grid, the row keeps its Reopen so the save can be tried again, and a save that is saved takes the
        // bar away (decisions 41, 44 and 46)
        [Test]
        public void Reopen_Failed_ShowsTheErrorBar()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(1, SampleFindings.Row(41, 4, Severity.High, FindingState.Suppressed)));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage { Outcome = TriageOutcome.Failed };
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 1);

                ReopenButton(page, 0)!.Click();
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);

                IElement bar = page.Find("fluent-message-bar");
                bool saveEnded = ReopenButton(page, 0)!.HasAttribute("disabled") is false;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(bar), Is.EqualTo("Can't save the change right now. The error is in the log."));
                    Assert.That(bar.GetAttribute("intent"), Is.EqualTo("error"));
                    Assert.That(bar.QuerySelector("fluent-button"), Is.Not.Null, "The bar can be dismissed");
                    Assert.That(page.Markup.IndexOf("fluent-message-bar", StringComparison.Ordinal), Is.LessThan(page.Markup.IndexOf("<table", StringComparison.Ordinal)));
                    Assert.That(saveEnded, Is.True);
                    Assert.That(notifications.Toasts, Is.Empty);
                    Assert.That(queries.ListCalls, Is.EqualTo(1), "Nothing changed, so nothing is read");
                    Assert.That(StatusOf(page, 0), Is.EqualTo("Suppressed"));
                }

                triage.Outcome = TriageOutcome.Saved;
                ReopenButton(page, 0)!.Click();
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 0);
                Assert.That(notifications.Toasts, Has.Count.EqualTo(1));
            }
        }

        // The page closes while Reopen saves: the save is given the page's own token and is cancelled with it, which is neither a
        // failed save nor a change, so the page shows nothing, reads nothing and throws nothing (decision 46)
        [Test]
        public async Task Reopen_WhenThePageClosesMidSave_CancelsTheSaveAndShowsNothing()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(1, SampleFindings.Row(41, 4, Severity.High, FindingState.Suppressed)));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            triage.Hold();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 1);
                ReopenButton(page, 0)!.Click();
                page.WaitForState(() => triage.Calls.Count == 1);

                await context.DisposeComponentsAsync();
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(triage.LastToken.IsCancellationRequested, Is.True);
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                    Assert.That(notifications.Toasts, Is.Empty);
                    Assert.That(queries.ListCalls, Is.EqualTo(1));
                }
            }
        }

        // Changed: the finding was not in the state the row showed, so nothing was saved and there is no toast; the page reads
        // again at once and says so in the warning bar, as for Mark false positive (decisions 41 and 44)
        [Test]
        public void Reopen_Changed_ShowsTheChangedBar()
        {
            FindingRow shown = SampleFindings.Row(41, 4, Severity.High, FindingState.Suppressed);
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(SampleFindings.PageOf(1, shown)),
                () => Task.FromResult(SampleFindings.PageOf(1, shown with { State = FindingState.Resolved })));
            FakeNotificationService notifications = new FakeNotificationService();
            using (BunitContext context = TriageContext(queries, new FakeFindingTriage { Outcome = TriageOutcome.Changed }, notifications))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 1);

                ReopenButton(page, 0)!.Click();
                page.WaitForState(() => queries.ListCalls == 2 && page.FindAll("fluent-message-bar").Count == 1 && StatusOf(page, 0) == "Resolved");

                IElement bar = page.Find("fluent-message-bar");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(bar), Is.EqualTo("This finding changed before your change was saved, so nothing was saved. It now shows its latest state."));
                    Assert.That(bar.GetAttribute("intent"), Is.EqualTo("warning"));
                    Assert.That(notifications.Toasts, Is.Empty);
                }
            }
        }

        // Saved from the dialog: the toast has an Undo action as well as the finding's name (decision 47)
        [Test]
        public void Dialog_Saved_ToastHasUndo()
        {
            FakeNotificationService notifications = new FakeNotificationService();
            using (BunitContext context = TriageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(1, SampleFindings.Row(40, 4))), new FakeFindingTriage(), notifications))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);

                MarkFrom(page, 0);
                page.WaitForState(() => notifications.Toasts.Count == 1);

                ShownToast toast = notifications.Toasts.Single();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(toast.Title, Is.EqualTo("Marked false positive"));
                    Assert.That(toast.Message, Is.EqualTo("SQL built from strings."));
                    Assert.That(toast.ActionLabel, Is.EqualTo("Undo"));
                }
            }
        }

        // Undo reopens the finding from the state just saved, Suppressed, with a token of its own, and the page reads again so the
        // row is Open once more, with no toast of its own and no bar (decision 47)
        [Test]
        public async Task Undo_AfterMarkFalsePositive_ReopensFromSuppressedAndReReads()
        {
            FindingRow open = SampleFindings.Row(40, 4);
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(SampleFindings.PageOf(1, open)),
                () => Task.FromResult(SampleFindings.PageOf(1, open with { State = FindingState.Suppressed })),
                () => Task.FromResult(SampleFindings.PageOf(1, open)));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 1);
                MarkFrom(page, 0);
                page.WaitForState(() => queries.ListCalls == 2 && StatusOf(page, 0) == "Suppressed");

                await notifications.ClickActionAsync();
                page.WaitForState(() => queries.ListCalls == 3 && StatusOf(page, 0) == "Open");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(triage.Calls.Select(call => (call.Method, call.FindingId, call.State)), Is.EqualTo(new (string, int, FindingState?)[]
                    {
                        ("MarkFalsePositiveAsync", 40, null),
                        ("ReopenAsync", 40, FindingState.Suppressed)
                    }));
                    Assert.That(triage.LastToken.CanBeCanceled, Is.False, "Its own token, not the page's");
                    Assert.That(notifications.Toasts, Has.Count.EqualTo(1));
                    Assert.That(page.FindAll("fluent-message-bar"), Is.Empty);
                }
            }
        }

        // Undo after something else changed the finding: nothing is saved, and the page says so in the Changed bar and shows the
        // latest state, with no toast, which is only for a page that has gone (decisions 41 and 47)
        [Test]
        public async Task Undo_AfterTheFindingChanged_ShowsTheChangedBar()
        {
            FindingRow open = SampleFindings.Row(40, 4);
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(SampleFindings.PageOf(1, open)),
                () => Task.FromResult(SampleFindings.PageOf(1, open with { State = FindingState.Suppressed })),
                () => Task.FromResult(SampleFindings.PageOf(1, open with { State = FindingState.Resolved })));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 1);
                MarkFrom(page, 0);
                page.WaitForState(() => queries.ListCalls == 2 && StatusOf(page, 0) == "Suppressed");
                triage.Outcome = TriageOutcome.Changed;

                await notifications.ClickActionAsync();
                page.WaitForState(() => queries.ListCalls == 3 && page.FindAll("fluent-message-bar").Count == 1 && StatusOf(page, 0) == "Resolved");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("fluent-message-bar")), Does.StartWith("This finding changed before your change was saved"));
                    Assert.That(notifications.Toasts.Select(toast => toast.Title), Is.EqualTo(new[] { "Marked false positive" }));
                }
            }
        }

        // Undo when the save fails: the page shows the Failed bar, with no toast, and nothing is read since nothing changed
        // (decisions 46 and 47)
        [Test]
        public async Task Undo_Failed_ShowsTheErrorBar()
        {
            FindingRow open = SampleFindings.Row(40, 4);
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(SampleFindings.PageOf(1, open)),
                () => Task.FromResult(SampleFindings.PageOf(1, open with { State = FindingState.Suppressed })));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 1);
                MarkFrom(page, 0);
                page.WaitForState(() => queries.ListCalls == 2 && StatusOf(page, 0) == "Suppressed");
                triage.Outcome = TriageOutcome.Failed;

                await notifications.ClickActionAsync();
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("fluent-message-bar")), Is.EqualTo("Can't save the change right now. The error is in the log."));
                    Assert.That(queries.ListCalls, Is.EqualTo(2));
                    Assert.That(notifications.Toasts.Select(toast => toast.Title), Is.EqualTo(new[] { "Marked false positive" }));
                }
            }
        }

        // The toast outlives the page: Undo clicked after leaving still reopens the finding, with its own token and not the
        // closed page's, and touches nothing of the closed page: a closed page that was told would read again to show the
        // outcome, and it reads nothing (decision 47; Issue 5 plan, Review Focus 5)
        [Test]
        public async Task Undo_AfterThePageClosed_StillReopens()
        {
            FindingRow open = SampleFindings.Row(40, 4);
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(SampleFindings.PageOf(1, open)),
                () => Task.FromResult(SampleFindings.PageOf(1, open with { State = FindingState.Suppressed })));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 1);
                MarkFrom(page, 0);
                page.WaitForState(() => queries.ListCalls == 2 && StatusOf(page, 0) == "Suppressed");
                await context.DisposeComponentsAsync();
                triage.Outcome = TriageOutcome.Changed;

                await notifications.ClickActionAsync();
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(triage.Calls.Last(), Is.EqualTo(new TriageCall("ReopenAsync", 40, null, null, FindingState.Suppressed)));
                    Assert.That(triage.LastToken.CanBeCanceled, Is.False, "Not the closed page's token, which is cancelled");
                    Assert.That(queries.ListCalls, Is.EqualTo(2), "The closed page reads again for nothing, and so shows no Changed bar");
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                }
            }
        }

        // Undo clicked after leaving the page, when the save is not saved: the closed page has no bar to show it in, so the
        // outcome is told in a toast of its own, a warning for Changed and an error for Failed, with no action, through the
        // circuit's notification service, which outlives the page (decision 47)
        [TestCase(TriageOutcome.Changed, ToastIntent.Warning, "SQL built from strings changed before the undo was saved, so nothing was saved.")]
        [TestCase(TriageOutcome.Failed, ToastIntent.Error, "Can't save the change right now. The error is in the log.")]
        public async Task Undo_NotSavedAfterThePageClosed_ShowsItsOutcomeInAToast(TriageOutcome outcome, ToastIntent intent, string message)
        {
            FindingRow open = SampleFindings.Row(40, 4);
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(SampleFindings.PageOf(1, open)),
                () => Task.FromResult(SampleFindings.PageOf(1, open with { State = FindingState.Suppressed })));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 1);
                MarkFrom(page, 0);
                page.WaitForState(() => queries.ListCalls == 2 && StatusOf(page, 0) == "Suppressed");
                await context.DisposeComponentsAsync();
                triage.Outcome = outcome;

                await notifications.ClickActionAsync();
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(notifications.Toasts.Select(toast => toast.Title), Is.EqualTo(new[] { "Marked false positive", "Undo not saved" }));
                    Assert.That(notifications.Toasts.Last(), Is.EqualTo(new ShownToast(intent, "Undo not saved", message, null, null)));
                    Assert.That(queries.ListCalls, Is.EqualTo(2), "The closed page reads nothing");
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                }
            }
        }

        // Undo saved after leaving the page needs no word: the toast that held it closes, and the finding is as it was before
        [Test]
        public async Task Undo_SavedAfterThePageClosed_ShowsNoToast()
        {
            FindingRow open = SampleFindings.Row(40, 4);
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(SampleFindings.PageOf(1, open)),
                () => Task.FromResult(SampleFindings.PageOf(1, open with { State = FindingState.Suppressed })));
            FakeNotificationService notifications = new FakeNotificationService();
            FakeFindingTriage triage = new FakeFindingTriage();
            using (BunitContext context = TriageContext(queries, triage, notifications))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=All", 1);
                MarkFrom(page, 0);
                page.WaitForState(() => queries.ListCalls == 2 && StatusOf(page, 0) == "Suppressed");
                await context.DisposeComponentsAsync();

                await notifications.ClickActionAsync();
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(triage.Calls.Last(), Is.EqualTo(new TriageCall("ReopenAsync", 40, null, null, FindingState.Suppressed)));
                    Assert.That(notifications.Toasts.Select(toast => toast.Title), Is.EqualTo(new[] { "Marked false positive" }));
                }
            }
        }


        // Beside the filters, the noun following the matching count; with fewer matching than exist, "filtered from" the
        // total, which counts every state (decision 28)
        [TestCase(41, 41, "41 findings")]
        [TestCase(1, 1, "1 finding")]
        [TestCase(25, 41, "25 findings, filtered from 41")]
        [TestCase(1, 41, "1 finding, filtered from 41")]
        public void Render_Counts(int matching, int total, string expected)
        {
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(new FindingPage(Rows(Math.Min(matching, 50)), matching, total)), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", Math.Min(matching, 50));

                Assert.That(page.Find(".count").TextContent, Is.EqualTo(expected));
            }
        }

        // A shared link opens on its filters: the repository by its Repositories.Id, severities and types by name sent in
        // the enum's order, the status and the search (decision 27)
        [Test]
        public void Open_WithAQuery_ReadsWithItsFilter()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 3)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?repo=3&severity=Critical&severity=High&type=Secret&status=Suppressed&q=appsettings", 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastFilter?.RepositoryId, Is.EqualTo(3));
                    Assert.That(queries.LastFilter?.Severities, Is.EqualTo(new[] { Severity.High, Severity.Critical }));
                    Assert.That(queries.LastFilter?.Types, Is.EqualTo(new[] { ScannerType.Secret }));
                    Assert.That(queries.LastFilter?.State, Is.EqualTo(FindingState.Suppressed));
                    Assert.That(queries.LastFilter?.Search, Is.EqualTo("appsettings"));
                    Assert.That(queries.LastSkip, Is.Zero);
                    Assert.That(queries.LastTake, Is.EqualTo(Findings.PageSize));
                    Assert.That(SelectedOption(page), Is.EqualTo("Kudos-Wall · Kudos Wall"));
                    Assert.That(Pressed(SeverityChips(page)), Is.EqualTo(new[] { "Critical", "High" }));
                    Assert.That(Pressed(TypeChips(page)), Is.EqualTo(new[] { "Secret" }));
                    Assert.That(Pressed(StatusButtons(page)), Is.EqualTo(new[] { "Suppressed" }));
                    Assert.That(page.Find("fluent-text-input").GetAttribute("value"), Is.EqualTo("appsettings"));
                    Assert.That(page.FindAll(".toolbar a"), Has.Count.EqualTo(1));
                    Assert.That(queries.ListCalls, Is.EqualTo(1));
                }
            }
        }

        // A hand-edited or stale URL, which must not throw (Issue 5 plan, Review Focus 1): repo is a negative number, read
        // as a string so Blazor does not throw, and is no Id; "1" is not a severity name, though Enum.TryParse would take it
        // for Medium; names are read ignoring case; an unknown type is left out; the first known status wins, ignoring
        // case; and "%" is a search as itself
        [Test]
        public void Open_WithAMalformedQuery_KeepsWhatItCanRead()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?repo=-3&severity=1&severity=high&type=Nope&status=all&status=Open&q=%25", 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                    Assert.That(queries.LastFilter?.RepositoryId, Is.Null);
                    Assert.That(queries.LastFilter?.Severities, Is.EqualTo(new[] { Severity.High }));
                    Assert.That(queries.LastFilter?.Types, Is.Empty);
                    Assert.That(queries.LastFilter?.State, Is.Null);
                    Assert.That(queries.LastFilter?.Search, Is.EqualTo("%"));
                    Assert.That(SelectedOption(page), Is.EqualTo("All repositories"));
                    Assert.That(Pressed(SeverityChips(page)), Is.EqualTo(new[] { "High" }));
                    Assert.That(Pressed(TypeChips(page)), Is.Empty);
                    Assert.That(Pressed(StatusButtons(page)), Is.EqualTo(new[] { "All" }));
                    Assert.That(page.Find("fluent-text-input").GetAttribute("value"), Is.EqualTo("%"));
                }
            }
        }

        // The first known status in URL order wins, ignoring case, and none known means Open (Issue 5 plan, Review Focus 1)
        [TestCase("status=Resolved&status=Suppressed", FindingState.Resolved)]
        [TestCase("status=Nope&status=suppressed&status=All", FindingState.Suppressed)]
        [TestCase("status=1&status=Resolved", FindingState.Resolved)]
        [TestCase("status=Nope", FindingState.Open)]
        [TestCase("status=", FindingState.Open)]
        [TestCase("status=0", FindingState.Open)]
        public void Open_WithSeveralStatuses_TakesTheFirstKnownOne(string query, FindingState expected)
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?" + query, 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastFilter?.State, Is.EqualTo(expected));
                    Assert.That(Pressed(StatusButtons(page)), Is.EqualTo(new[] { expected.ToString() }));
                }
            }
        }

        // The search is capped at 200 characters: a longer q is trimmed, then cut to its first 200 characters before the
        // read, as the box's own limit would have (decision 26)
        [Test]
        public void Open_WithAQueryOver200Characters_CutsItToTheFirst200()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                string overlong = "%20%20" + new string('a', 150) + new string('b', 150) + "%20%20";

                IRenderedComponent<Findings> page = WhenRead(context, "/findings?q=" + overlong, 1);

                string expected = new string('a', 150) + new string('b', 50);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastFilter?.Search, Is.EqualTo(expected));
                    Assert.That(page.Find("fluent-text-input").GetAttribute("value"), Is.EqualTo(expected));
                }
            }
        }

        // Exactly 200 is kept whole, and the cut never splits an emoji, whose two halves are no text and would end the page
        // when written back to the address (decision 26)
        [Test]
        public void Open_WithAQueryCutThroughAnEmoji_KeepsTheEmojiWhole()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                string cutThroughTheEmoji = new string('a', 199) + Uri.EscapeDataString("\U0001F600") + "tail";

                IRenderedComponent<Findings> page = WhenRead(context, "/findings?q=" + cutThroughTheEmoji, 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastFilter?.Search, Is.EqualTo(new string('a', 199)));
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                }
            }
        }

        [Test]
        public void Open_With200Characters_KeepsThemAll()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                WhenRead(context, "/findings?q=" + new string('a', 200), 1);

                Assert.That(queries.LastFilter?.Search, Is.EqualTo(new string('a', 200)));
            }
        }

        // A repository Id the scan database does not have is ignored, so every finding is read (decision 27)
        [Test]
        public void Open_WithAnUnknownRepository_ReadsAll()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(new FindingPage(Rows(14), 14, 14));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?repo=99", 14);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastFilter?.RepositoryId, Is.Null);
                    Assert.That(SelectedOption(page), Is.EqualTo("All repositories"));
                    Assert.That(page.Find(".count").TextContent, Is.EqualTo("14 findings"));
                }
            }
        }

        // A repository chosen: read at once, and written to the URL in place of the last entry, so Back leaves the page; the
        // URL coming back is the page's own filter, so it is not read twice (decision 27)
        [Test]
        public async Task Select_ARepository_ReadsAndWritesTheUrl()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 6)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);

                Choose(page, "victim-repo · Kudos Wall · 36c582af");
                page.WaitForState(() => queries.ListCalls == 2);
                await AfterQueuedWorkAsync(context);

                NavigationHistory written = LastNavigation(context);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastFilter?.RepositoryId, Is.EqualTo(6));
                    Assert.That(PathAndQuery(written), Is.EqualTo("/findings?repo=6"));
                    Assert.That(written.Options.ReplaceHistoryEntry, Is.True);
                    Assert.That(SelectedOption(page), Is.EqualTo("victim-repo · Kudos Wall · 36c582af"));
                    Assert.That(page.FindAll(".toolbar a"), Has.Count.EqualTo(1));
                    Assert.That(queries.ListCalls, Is.EqualTo(2));
                }
            }
        }

        // Each control writes its own key, severities and types in the enum's order whichever was pressed first, and every
        // change goes back to the first page (decisions 27 and 29)
        [Test]
        public async Task Filters_Changed_WriteTheUrlInEnumOrderAndGoBackToPageOne()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(new FindingPage(Rows(50), 120, 120));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 50);
                NextPage(page);
                page.WaitForState(() => queries.ListCalls == 2 && PaginatorText(page) == "Page 2 of 3");

                // Critical first, then High: the URL and the query have High before Critical, the enum's order
                string[] urls = new string[6];
                int calls = 2;
                Press(SeverityChips(page), "Critical");
                page.WaitForState(() => queries.ListCalls == calls + 1 && PaginatorText(page) == "Page 1 of 3");
                calls++;
                await AfterQueuedWorkAsync(context);
                urls[0] = PathAndQuery(LastNavigation(context));
                IReadOnlyList<Severity>? afterCritical = queries.LastFilter?.Severities;
                int skipAfterFirst = queries.LastSkip;

                Press(SeverityChips(page), "High");
                page.WaitForState(() => queries.ListCalls == calls + 1);
                calls++;
                await AfterQueuedWorkAsync(context);
                urls[1] = PathAndQuery(LastNavigation(context));
                IReadOnlyList<Severity>? afterHigh = queries.LastFilter?.Severities;

                Press(TypeChips(page), "Package");
                page.WaitForState(() => queries.ListCalls == calls + 1);
                calls++;
                await AfterQueuedWorkAsync(context);
                urls[2] = PathAndQuery(LastNavigation(context));

                Press(TypeChips(page), "Secret");
                page.WaitForState(() => queries.ListCalls == calls + 1);
                calls++;
                await AfterQueuedWorkAsync(context);
                urls[3] = PathAndQuery(LastNavigation(context));
                IReadOnlyList<ScannerType>? types = queries.LastFilter?.Types;

                Press(StatusButtons(page), "Resolved");
                page.WaitForState(() => queries.ListCalls == calls + 1);
                calls++;
                await AfterQueuedWorkAsync(context);
                urls[4] = PathAndQuery(LastNavigation(context));

                Choose(page, "victim-repo · Kudos Wall · 36c582af");
                page.WaitForState(() => queries.ListCalls == calls + 1);
                await AfterQueuedWorkAsync(context);
                urls[5] = PathAndQuery(LastNavigation(context));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(afterCritical, Is.EqualTo(new[] { Severity.Critical }));
                    Assert.That(skipAfterFirst, Is.Zero);
                    Assert.That(afterHigh, Is.EqualTo(new[] { Severity.High, Severity.Critical }));
                    Assert.That(types, Is.EqualTo(new[] { ScannerType.Secret, ScannerType.Package }));
                    Assert.That(urls, Is.EqualTo(new[]
                    {
                        "/findings?severity=Critical",
                        "/findings?severity=High&severity=Critical",
                        "/findings?severity=High&severity=Critical&type=Package",
                        "/findings?severity=High&severity=Critical&type=Secret&type=Package",
                        "/findings?severity=High&severity=Critical&type=Secret&type=Package&status=Resolved",
                        "/findings?severity=High&severity=Critical&type=Secret&type=Package&status=Resolved&repo=6"
                    }));
                    Assert.That(queries.LastFilter?.State, Is.EqualTo(FindingState.Resolved));
                    Assert.That(queries.LastFilter?.RepositoryId, Is.EqualTo(6));
                    Assert.That(queries.LastSkip, Is.Zero);
                    Assert.That(PaginatorText(page), Is.EqualTo("Page 1 of 3"));
                }
            }
        }

        [Test]
        public async Task Chip_PressedAgain_Unpresses()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);
                Press(TypeChips(page), "Package");
                page.WaitForState(() => queries.ListCalls == 2);

                Press(TypeChips(page), "Package");
                page.WaitForState(() => queries.ListCalls == 3);
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastFilter?.Types, Is.Empty);
                    Assert.That(Pressed(TypeChips(page)), Is.Empty);
                    Assert.That(PathAndQuery(LastNavigation(context)), Is.EqualTo("/findings"));
                }
            }
        }

        // Open is the default, so it is left out of the URL; the others are written by name, and All too, since it is not
        // the default (decision 27)
        [Test]
        public async Task Status_Open_LeavesTheKeyOut()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=Suppressed", 1);

                Press(StatusButtons(page), "All");
                page.WaitForState(() => queries.ListCalls == 2);
                await AfterQueuedWorkAsync(context);
                string all = PathAndQuery(LastNavigation(context));
                FindingState? allState = queries.LastFilter?.State;

                Press(StatusButtons(page), "Open");
                page.WaitForState(() => queries.ListCalls == 3);
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(all, Is.EqualTo("/findings?status=All"));
                    Assert.That(allState, Is.Null);
                    Assert.That(PathAndQuery(LastNavigation(context)), Is.EqualTo("/findings"));
                    Assert.That(queries.LastFilter?.State, Is.EqualTo(FindingState.Open));
                    Assert.That(Pressed(StatusButtons(page)), Is.EqualTo(new[] { "Open" }));
                }
            }
        }

        // Fluent's toggle button flips its own Pressed on a click, and a status button pressed again changes no filter: the
        // pressed one must stay pressed, with nothing read and nothing written
        [Test]
        public async Task Status_PressedAgain_StaysPressedAndReadsNothing()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?status=Resolved", 1);
                int addressesBefore = context.Services.GetRequiredService<BunitNavigationManager>().History.Count;

                Press(StatusButtons(page), "Resolved");
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Pressed(StatusButtons(page)), Is.EqualTo(new[] { "Resolved" }));
                    Assert.That(queries.ListCalls, Is.EqualTo(1));
                    Assert.That(context.Services.GetRequiredService<BunitNavigationManager>().History, Has.Count.EqualTo(addressesBefore));
                }
            }
        }

        // Typed text is trimmed, read as the filter and written as q; text that is only spaces is no search and leaves q out
        // (decisions 26 and 27)
        [Test]
        public async Task Search_Typed_IsTrimmedAndWrittenAsQ()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);

                Type(page, "  appsettings.json  ");
                page.WaitForState(() => queries.ListCalls == 2);
                await AfterQueuedWorkAsync(context);
                string typed = PathAndQuery(LastNavigation(context));
                string? searched = queries.LastFilter?.Search;

                Type(page, "   ");
                page.WaitForState(() => queries.ListCalls == 3);
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(searched, Is.EqualTo("appsettings.json"));
                    Assert.That(typed, Is.EqualTo("/findings?q=appsettings.json"));
                    Assert.That(queries.LastFilter?.Search, Is.Null);
                    Assert.That(PathAndQuery(LastNavigation(context)), Is.EqualTo("/findings"));
                }
            }
        }

        // The box keeps what was typed. The search is read trimmed, but given back to the box trimmed, the space typed after
        // "azure" would be taken off when the person paused, found against the real page on 2026-10-15: Fluent shows a value
        // the page gives it that differs from the one the box holds, and the next letter then joined the two words.
        [Test]
        public async Task Search_TypedWithASpaceAtTheEnd_KeepsTheSpaceInTheBox()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);

                Type(page, "azure ");
                page.WaitForState(() => queries.ListCalls == 2);
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Find("fluent-text-input").GetAttribute("value"), Is.EqualTo("azure "));
                    Assert.That(queries.LastFilter?.Search, Is.EqualTo("azure"));
                }
            }
        }

        // A link that gives the box a search it does not hold replaces it; the one it holds, as typed, stays
        [Test]
        public void Navigate_ToAnotherSearch_ReplacesWhatTheBoxHolds()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?q=azure", 1);

                context.Services.GetRequiredService<NavigationManager>().NavigateTo("/findings?q=private");
                page.WaitForState(() => queries.ListCalls == 2);

                Assert.That(page.Find("fluent-text-input").GetAttribute("value"), Is.EqualTo("private"));
            }
        }

        // Typing a space after the text changes the search no more than the trimmed text does, so nothing is read again
        [Test]
        public async Task Search_TypedWithOnlyASpaceMore_ReadsNothing()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?q=appsettings", 1);

                Type(page, "appsettings ");
                await AfterQueuedWorkAsync(context);

                Assert.That(queries.ListCalls, Is.EqualTo(1));
            }
        }

        // Clear filters is the way back to the defaults, so it shows only away from them: a repository, a severity or type
        // chip, a status other than Open, or a search (decision 25)
        [TestCase("/findings", false)]
        [TestCase("/findings?status=Open", false)]
        [TestCase("/findings?repo=3", true)]
        [TestCase("/findings?severity=Low", true)]
        [TestCase("/findings?type=Package", true)]
        [TestCase("/findings?status=Suppressed", true)]
        [TestCase("/findings?status=All", true)]
        [TestCase("/findings?q=appsettings", true)]
        public void ClearFilters_ShownOnlyAwayFromTheDefaults(string address, bool shown)
        {
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4))), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, address, 1);

                IReadOnlyList<IElement> links = page.FindAll(".toolbar a").ToList();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(links, Has.Count.EqualTo(shown ? 1 : 0));
                    Assert.That(links.Select(TextOf), Is.EqualTo(shown ? new[] { "Clear filters" } : Array.Empty<string>()));
                    Assert.That(links.Select(link => link.GetAttribute("href")), Is.EqualTo(shown ? new[] { "/findings" } : Array.Empty<string>()));
                }
            }
        }

        // It follows the chips as they are pressed: shown once one is, gone once it is pressed off
        [Test]
        public void ClearFilters_FollowsTheFiltersAsTheyChange()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);
                Assert.That(page.FindAll(".toolbar a"), Is.Empty);

                Press(SeverityChips(page), "Critical");
                page.WaitForState(() => queries.ListCalls == 2);
                int whilePressed = page.FindAll(".toolbar a").Count;

                Press(SeverityChips(page), "Critical");
                page.WaitForState(() => queries.ListCalls == 3);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(whilePressed, Is.EqualTo(1));
                    Assert.That(page.FindAll(".toolbar a"), Is.Empty);
                }
            }
        }

        // The nav item or Clear filters used while filtered: the same page gets a URL with no query, clears its filters,
        // search box included, and reads again (Issue 4 plan, Review Focus 2)
        [Test]
        public void Navigate_ToTheBarePage_ClearsTheFiltersAndReads()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 3)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?repo=3&severity=High&type=Secret&status=Resolved&q=abc", 1);

                context.Services.GetRequiredService<NavigationManager>().NavigateTo("/findings");
                page.WaitForState(() => queries.ListCalls == 2 && Pressed(SeverityChips(page)).Count == 0);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastFilter?.RepositoryId, Is.Null);
                    Assert.That(queries.LastFilter?.Severities, Is.Empty);
                    Assert.That(queries.LastFilter?.Types, Is.Empty);
                    Assert.That(queries.LastFilter?.State, Is.EqualTo(FindingState.Open));
                    Assert.That(queries.LastFilter?.Search, Is.Null);
                    Assert.That(queries.LastSkip, Is.Zero);
                    Assert.That(SelectedOption(page), Is.EqualTo("All repositories"));
                    Assert.That(Pressed(TypeChips(page)), Is.Empty);
                    Assert.That(Pressed(StatusButtons(page)), Is.EqualTo(new[] { "Open" }));
                    Assert.That(page.Find("fluent-text-input").GetAttribute("value") ?? string.Empty, Is.Empty);
                    Assert.That(page.FindAll(".toolbar a"), Is.Empty);
                }
            }
        }

        // The finding's page goes back to this list as the person last left it, so the page keeps its address in a per-circuit
        // service (Issue 5 design, decision 35). Opened at an address, it is that address, relative to the base.
        [TestCase("/findings", "/findings")]
        [TestCase("/findings?repo=3&severity=High&status=Resolved&q=abc", "/findings?repo=3&severity=High&status=Resolved&q=abc")]
        [TestCase("/findings?severity=1&status=nonsense", "/findings?severity=1&status=nonsense")]
        public void Open_RemembersItsAddress(string address, string expected)
        {
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 3))), out _, out _, out _))
            {
                WhenRead(context, address, 1);

                Assert.That(context.Services.GetRequiredService<FindingsListAddress>().Address, Is.EqualTo(expected));
            }
        }

        // A filter changed on the page writes a new address, which is the one to go back to
        [Test]
        public void Filter_Changed_RemembersTheNewAddress()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);

                Press(SeverityChips(page), "Critical");
                page.WaitForState(() => queries.ListCalls == 2);
                string afterCritical = context.Services.GetRequiredService<FindingsListAddress>().Address;
                Press(StatusButtons(page), "All");
                page.WaitForState(() => queries.ListCalls == 3);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(afterCritical, Is.EqualTo("/findings?severity=Critical"));
                    Assert.That(context.Services.GetRequiredService<FindingsListAddress>().Address, Is.EqualTo("/findings?severity=Critical&status=All"));
                }
            }
        }

        // Pressing a chip off again goes back to the bare address, which is the one remembered
        [Test]
        public void Filter_ChangedBackToTheDefaults_RemembersTheBareAddress()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 1);

                Press(SeverityChips(page), "Critical");
                page.WaitForState(() => queries.ListCalls == 2);
                Press(SeverityChips(page), "Critical");
                page.WaitForState(() => queries.ListCalls == 3);

                Assert.That(context.Services.GetRequiredService<FindingsListAddress>().Address, Is.EqualTo("/findings"));
            }
        }

        // The nav item or Clear filters used while filtered is where the person is now, whatever the page wrote before
        [Test]
        public void Navigate_ToTheBarePage_RemembersTheBareAddress()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 3)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?repo=3&severity=High", 1);
                string opened = context.Services.GetRequiredService<FindingsListAddress>().Address;

                context.Services.GetRequiredService<NavigationManager>().NavigateTo("/findings");
                page.WaitForState(() => queries.ListCalls == 2);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(opened, Is.EqualTo("/findings?repo=3&severity=High"));
                    Assert.That(context.Services.GetRequiredService<FindingsListAddress>().Address, Is.EqualTo("/findings"));
                }
            }
        }

        // Clicks faster than the address updates come back, as in a circuit: the address to go back to is the last one written,
        // which the browser ends on, though neither write has come back yet
        [Test]
        public void Filters_ClickedFasterThanTheirEchoes_RememberTheLastWrite()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            HeldNavigationManager navigation = new HeldNavigationManager("/findings");
            using (BunitContext context = HeldPageContext(queries, navigation))
            {
                IRenderedComponent<Findings> page = context.Render<Findings>();
                page.WaitForState(() => Rows(page).Count == 1 && page.FindAll(".fluent-skeleton").Count == 0);

                Press(SeverityChips(page), "Critical");
                page.WaitForState(() => queries.ListCalls == 2);
                Press(TypeChips(page), "Package");
                page.WaitForState(() => queries.ListCalls == 3);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(navigation.Held, Has.Count.EqualTo(2), "Neither write has come back");
                    Assert.That(context.Services.GetRequiredService<FindingsListAddress>().Address, Is.EqualTo("/findings?severity=Critical&type=Package"));
                }
            }
        }

        // Filter clicks faster than the page's own address updates come back, as in a circuit: Critical, then Package, the
        // first echo, then Resolved, and the other echoes. Each is the page's own write and is ignored, so all three stand
        // and no echo is read (Issue 4a design, decisions 9 and 11).
        [Test]
        public async Task Filters_ClickedFasterThanTheirEchoes_AllStand()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(41, SampleFindings.Row(1, 4)));
            HeldNavigationManager navigation = new HeldNavigationManager("/findings");
            using (BunitContext context = HeldPageContext(queries, navigation))
            {
                IRenderedComponent<Findings> page = context.Render<Findings>();
                page.WaitForState(() => Rows(page).Count == 1 && page.FindAll(".fluent-skeleton").Count == 0);

                Press(SeverityChips(page), "Critical");
                page.WaitForState(() => queries.ListCalls == 2);
                Press(TypeChips(page), "Package");
                page.WaitForState(() => queries.ListCalls == 3);
                await context.Renderer.Dispatcher.InvokeAsync(navigation.ReleaseNext);
                int readsBeforeResolved = queries.ListCalls;
                Press(StatusButtons(page), "Resolved");
                page.WaitForState(() => queries.ListCalls == readsBeforeResolved + 1);
                await context.Renderer.Dispatcher.InvokeAsync(navigation.ReleaseNext);
                await context.Renderer.Dispatcher.InvokeAsync(navigation.ReleaseNext);
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Pressed(SeverityChips(page)), Is.EqualTo(new[] { "Critical" }));
                    Assert.That(Pressed(TypeChips(page)), Is.EqualTo(new[] { "Package" }));
                    Assert.That(Pressed(StatusButtons(page)), Is.EqualTo(new[] { "Resolved" }));
                    Assert.That(queries.LastFilter?.Severities, Is.EqualTo(new[] { Severity.Critical }));
                    Assert.That(queries.LastFilter?.Types, Is.EqualTo(new[] { ScannerType.Package }));
                    Assert.That(queries.LastFilter?.State, Is.EqualTo(FindingState.Resolved));
                    Assert.That(new Uri(navigation.Uri).PathAndQuery, Is.EqualTo("/findings?severity=Critical&type=Package&status=Resolved"));
                    Assert.That(navigation.Held, Is.Empty);
                    // The first read and one for each click: no echo is read
                    Assert.That(queries.ListCalls, Is.EqualTo(4));
                }
            }
        }

        // Fluent's paginator under the grid only when more than one page of findings matches (decision 29)
        [Test]
        public void Render_FiftyMatching_HasNoPaginator()
        {
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(new FindingPage(Rows(50), 50, 50)), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 50);

                Assert.That(page.FindAll(".fluent-paginator"), Is.Empty);
            }
        }

        [Test]
        public void Render_FiftyOneMatching_HasAPaginator()
        {
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(new FindingPage(Rows(50), 51, 51)), out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 50);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.FindAll(".fluent-paginator"), Has.Count.EqualTo(1));
                    Assert.That(PaginatorText(page), Is.EqualTo("Page 1 of 2"));
                }
            }
        }

        // Each page is read on its own, 50 findings at a time, in SQL (decision 29)
        [Test]
        public void Page_Two_AsksForTheNextFifty()
        {
            FindingRow oldest = SampleFindings.Row(1, 2, Severity.Low);
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(new FindingPage(Rows(50), 51, 51)),
                () => Task.FromResult(new FindingPage(new[] { oldest }, 51, 51)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 50);

                NextPage(page);
                page.WaitForState(() => Rows(page).Count == 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastSkip, Is.EqualTo(50));
                    Assert.That(queries.LastTake, Is.EqualTo(50));
                    Assert.That(Names(page), Is.EqualTo(new[] { "Power Platform ALM" }));
                    Assert.That(PaginatorText(page), Is.EqualTo("Page 2 of 2"));
                }
            }
        }

        // A re-read can find fewer findings than a page back: Open is the default filter and shrinks whenever a scan resolves
        // some. On page 2 of 51 matching, the re-read finds 50 and nothing on page 2. Fluent's paginator moves its own index to
        // the last page when the total falls, but nothing reads that page, so the grid stood empty ("No data to show.") until
        // the next re-read. The same read now goes on to the last page (decision 30).
        [Test]
        public async Task ReRead_ThatEmptiesTheCurrentPage_ReadsTheLastPageInTheSameRead()
        {
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(new FindingPage(Rows(50), 51, 57)),
                () => Task.FromResult(new FindingPage(new[] { SampleFindings.Row(1, 2, Severity.Low) }, 51, 57)),
                () => Task.FromResult(new FindingPage(Array.Empty<FindingRow>(), 50, 57)),
                () => Task.FromResult(new FindingPage(Rows(50), 50, 57)));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 50);
                NextPage(page);
                page.WaitForState(() => Rows(page).Count == 1 && PaginatorText(page) == "Page 2 of 2");

                clock.Advance(Findings.ReReadInterval);
                page.WaitForState(() => queries.ListCalls >= 3);
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Rows(page), Has.Count.EqualTo(50));
                    Assert.That(TextOf(page), Does.Not.Contain("No data to show"));
                    Assert.That(page.Find(".count").TextContent, Is.EqualTo("50 findings, filtered from 57"));
                    Assert.That(page.FindAll(".fluent-paginator"), Is.Empty);
                    Assert.That(queries.LastSkip, Is.Zero);
                    Assert.That(queries.ListCalls, Is.EqualTo(4), "The re-read read the page that was gone, and the last page, and nothing more");
                }
            }
        }

        // The same with pages left: on page 3 of 120 matching the re-read finds 60, so the last page is 2, and the paginator
        // and the rows say so
        [Test]
        public async Task ReRead_ThatLeavesFewerPages_ReadsTheNewLastPage()
        {
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(new FindingPage(Rows(50), 120, 130)),
                () => Task.FromResult(new FindingPage(Rows(50), 120, 130)),
                () => Task.FromResult(new FindingPage(Rows(20), 120, 130)),
                () => Task.FromResult(new FindingPage(Array.Empty<FindingRow>(), 60, 70)),
                () => Task.FromResult(new FindingPage(new[] { SampleFindings.Row(1, 2, Severity.Low) }, 60, 70)));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 50);
                NextPage(page);
                page.WaitForState(() => queries.ListCalls == 2 && PaginatorText(page) == "Page 2 of 3");
                NextPage(page);
                page.WaitForState(() => Rows(page).Count == 20 && PaginatorText(page) == "Page 3 of 3");

                clock.Advance(Findings.ReReadInterval);
                page.WaitForState(() => queries.ListCalls >= 4);
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Rows(page), Has.Count.EqualTo(1));
                    Assert.That(PaginatorText(page), Is.EqualTo("Page 2 of 2"));
                    Assert.That(page.Find(".count").TextContent, Is.EqualTo("60 findings, filtered from 70"));
                    Assert.That(queries.LastSkip, Is.EqualTo(50));
                    Assert.That(queries.ListCalls, Is.EqualTo(5));
                }
            }
        }

        // A re-read that finds nothing at all matching has no last page to go to: it shows the empty state from the one read
        [Test]
        public async Task ReRead_ThatFindsNothingMatching_ReadsOnceAndShowsTheEmptyState()
        {
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(new FindingPage(Rows(3), 3, 3)),
                () => Task.FromResult(new FindingPage(Array.Empty<FindingRow>(), 0, 3)));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 3);

                clock.Advance(Findings.ReReadInterval);
                page.WaitForState(() => queries.ListCalls >= 2);
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Find(".panel h2").TextContent, Is.EqualTo("No open findings"));
                    Assert.That(page.Find(".count").TextContent, Is.EqualTo("0 findings, filtered from 3"));
                    Assert.That(queries.ListCalls, Is.EqualTo(2));
                }
            }
        }

        // A new finding should appear without a reload: the page reads again every 10 seconds, the same filter and the same
        // page (decision 30)
        [Test]
        public void ReRead_AfterTenSeconds_ReadsAgainWithTheSameFilterAndPage()
        {
            FindingRow found = SampleFindings.Row(1, 4, Severity.Critical);
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(new FindingPage(Rows(50), 51, 51)),
                () => Task.FromResult(new FindingPage(new[] { SampleFindings.Row(2, 4) }, 51, 51)),
                () => Task.FromResult(new FindingPage(new[] { found }, 51, 51)));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings?repo=4&severity=Critical&severity=High&q=sql", 50);
                NextPage(page);
                page.WaitForState(() => Rows(page).Count == 1 && Badges(page).Single() == "High");

                clock.Advance(TimeSpan.FromSeconds(9));
                Assert.That(queries.ListCalls, Is.EqualTo(2));
                clock.Advance(TimeSpan.FromSeconds(1));
                page.WaitForState(() => Badges(page).SingleOrDefault() == "Critical");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.ListCalls, Is.EqualTo(3));
                    Assert.That(queries.LastFilter?.RepositoryId, Is.EqualTo(4));
                    Assert.That(queries.LastFilter?.Severities, Is.EqualTo(new[] { Severity.High, Severity.Critical }));
                    Assert.That(queries.LastFilter?.Search, Is.EqualTo("sql"));
                    Assert.That(queries.LastSkip, Is.EqualTo(50));
                    Assert.That(queries.LastTake, Is.EqualTo(50));
                    Assert.That(PaginatorText(page), Is.EqualTo("Page 2 of 2"));
                }
            }
        }

        // Stale rows with a clear warning beat a blank page, and one outage is one Error line and one Information line when
        // it reads again (decision 33)
        [Test]
        public void ReRead_WhenItFailsAndReadsAgain_KeepsTheRowsAndLogsEachOnce()
        {
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(new FindingPage(Rows(3), 3, 3)),
                () => throw new InvalidOperationException("The database went away"),
                () => throw new InvalidOperationException("The database is still away"),
                () => Task.FromResult(new FindingPage(Rows(3), 3, 3)));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<Findings> logger, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 3);

                clock.Advance(Findings.ReReadInterval);
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);
                int rowsWhileFailing = Rows(page).Count;
                string countWhileFailing = page.Find(".count").TextContent;
                clock.Advance(Findings.ReReadInterval);
                page.WaitForState(() => queries.ListCalls == 3);
                clock.Advance(Findings.ReReadInterval);
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 0);

                page.WaitForAssertion(() =>
                {
                    IReadOnlyList<FakeLogRecord> records = logger.Collector.GetSnapshot();
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(rowsWhileFailing, Is.EqualTo(3));
                        Assert.That(countWhileFailing, Is.EqualTo("3 findings"));
                        Assert.That(records.Select(record => record.Level), Is.EqualTo(new[] { LogLevel.Error, LogLevel.Information }));
                        Assert.That(records[0].Message, Is.EqualTo("Could not read the scan database for the Findings page"));
                        Assert.That(records[1].Message, Is.EqualTo("The Findings page can read the scan database again"));
                        Assert.That(Rows(page), Has.Count.EqualTo(3));
                    }
                });
            }
        }

        // A re-read's bar is the read-failed bar, with the same words, above the rows that stay
        [Test]
        public void ReRead_WhenItFails_ShowsTheErrorBarAboveTheRows()
        {
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(new FindingPage(Rows(3), 3, 3)),
                () => throw new InvalidOperationException("The database went away"));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 3);

                clock.Advance(Findings.ReReadInterval);
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("fluent-message-bar")), Does.Contain(ReadFailedText));
                    Assert.That(page.Find("fluent-message-bar").GetAttribute("intent"), Is.EqualTo("error"));
                    Assert.That(page.Markup.IndexOf("fluent-message-bar", StringComparison.Ordinal), Is.LessThan(page.Markup.IndexOf("<table", StringComparison.Ordinal)));
                    Assert.That(Rows(page), Has.Count.EqualTo(3));
                }
            }
        }

        // Prerendering read and persisted the page and the repository list; the interactive render uses them, so a page view
        // reads once (decision 30)
        [Test]
        public void Render_AfterPrerendering_UsesThePersistedPage()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(0));
            using (BunitContext context = PageContext(queries, out _, out _, out BunitPersistentComponentState state))
            {
                state.Persist(Findings.PersistedStateKey, new Findings.PersistedState(new FindingPage(Rows(14), 14, 20), SampleScanRuns.Options(), ReadFailed: false));

                IRenderedComponent<Findings> page = Open(context, "/findings");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Rows(page), Has.Count.EqualTo(14));
                    Assert.That(page.Find(".count").TextContent, Is.EqualTo("14 findings, filtered from 20"));
                    Assert.That(Options(page), Has.Count.EqualTo(7));
                    Assert.That(queries.ListCalls, Is.Zero);
                }
            }
        }

        // The page restored from prerendering works its twins out from the restored repository list, as a read does
        [Test]
        public void Render_AfterPrerendering_ShowsTheTwinsProjectLines()
        {
            FindingPage findings = SampleFindings.PageOf(2, SampleFindings.Row(13, 1), SampleFindings.Row(12, 6));
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(SampleFindings.PageOf(0)), out _, out _, out BunitPersistentComponentState state))
            {
                state.Persist(Findings.PersistedStateKey, new Findings.PersistedState(findings, SampleScanRuns.Options(), ReadFailed: false));

                IRenderedComponent<Findings> page = Open(context, "/findings");

                IReadOnlyDictionary<string, string> projectLines = ProjectLines(page);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(projectLines["Azure DevOps ID 36c582af-93e3-1074-ddb1-59e2d924a496"], Is.EqualTo("Kudos Wall · 36c582af"));
                    Assert.That(projectLines["Azure DevOps ID a94e21f6-edd0-4fa7-be1e-100495de6249"], Is.EqualTo("Kudos Wall · a94e21f6"));
                }
            }
        }

        // A failure found while prerendering is shown and already logged; the timer tries again (decision 33)
        [Test]
        public void Render_AfterAFailedPrerender_ShowsTheErrorWithoutReadingOrLogging()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(new FindingPage(Rows(3), 3, 3));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<Findings> logger, out BunitPersistentComponentState state))
            {
                state.Persist(Findings.PersistedStateKey, new Findings.PersistedState(Page: null, Repositories: null, ReadFailed: true));

                IRenderedComponent<Findings> page = Open(context, "/findings");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("fluent-message-bar")), Does.Contain(ReadFailedText));
                    Assert.That(queries.ListCalls, Is.Zero);
                    Assert.That(logger.Collector.Count, Is.Zero);
                }

                clock.Advance(Findings.ReReadInterval);

                page.WaitForState(() => Rows(page).Count == 3);
                Assert.That(logger.LatestRecord.Message, Is.EqualTo("The Findings page can read the scan database again"));
            }
        }

        [Test]
        public void Render_WhenPersistingSavesThePage()
        {
            FindingPage findings = new FindingPage(Rows(3), 3, 14);
            using (BunitContext context = PageContext(FakeFindingQueries.Returning(findings), out _, out _, out BunitPersistentComponentState state))
            {
                WhenRead(context, "/findings", 3);

                state.TriggerOnPersisting();

                bool found = state.TryTake(Findings.PersistedStateKey, out Findings.PersistedState? saved);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(found, Is.True);
                    Assert.That(saved?.Page?.Rows, Is.EqualTo(findings.Rows));
                    Assert.That(saved?.Page?.MatchingCount, Is.EqualTo(3));
                    Assert.That(saved?.Page?.TotalCount, Is.EqualTo(14));
                    Assert.That(saved?.Repositories, Is.EqualTo(SampleScanRuns.Options()));
                    Assert.That(saved?.ReadFailed, Is.False);
                }
            }
        }

        // Leaving the page: the timer stops, nothing is read after, and nothing throws (decision 30)
        [Test]
        public async Task Dispose_StopsTheReRead()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(new FindingPage(Rows(3), 3, 3));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                WhenRead(context, "/findings", 3);
                int readsBefore = queries.ListCalls;

                await context.DisposeComponentsAsync();
                clock.Advance(TimeSpan.FromSeconds(30));
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                    Assert.That(queries.ListCalls, Is.EqualTo(readsBefore));
                }
            }
        }

        // Microsoft.Data.SqlClient can report a command the page cancelled as a SqlException rather than a cancellation: the
        // page went away, so the read is not a failed one and nothing is logged (decision 33)
        [Test]
        public async Task Dispose_WhileAReadRunsThatThenThrows_LogsNothing()
        {
            TaskCompletionSource<FindingPage> reRead = new TaskCompletionSource<FindingPage>();
            FakeFindingQueries queries = new FakeFindingQueries(
                () => Task.FromResult(new FindingPage(Rows(3), 3, 3)),
                () => reRead.Task);
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<Findings> logger, out _))
            {
                IRenderedComponent<Findings> page = WhenRead(context, "/findings", 3);
                clock.Advance(Findings.ReReadInterval);
                page.WaitForState(() => queries.ListCalls == 2);

                await context.DisposeComponentsAsync();
                reRead.SetException(new InvalidOperationException("Operation cancelled by user."));
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastToken.IsCancellationRequested, Is.True);
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                    Assert.That(logger.Collector.Count, Is.Zero);
                }
            }
        }

        // Fluent's context with the page's services: the queries, a clock at Now that only the test moves, a logger the test
        // can read, the address the finding's page goes back to, and the persisted component state a test can play
        // prerendering with
        private static BunitContext PageContext(FakeFindingQueries queries, out FakeTimeProvider clock, out FakeLogger<Findings> logger, out BunitPersistentComponentState state)
        {
            BunitContext context = FluentTestContext.Create();
            clock = new FakeTimeProvider(Now);
            logger = new FakeLogger<Findings>();
            context.Services.AddSingleton<IFindingQueries>(queries);
            context.Services.AddSingleton<TimeProvider>(clock);
            context.Services.AddSingleton<ILogger<Findings>>(logger);
            context.Services.AddSingleton(new FindingsListAddress());
            // The page draws its Mark false positive dialog, which takes the triage
            context.Services.AddSingleton<IFindingTriage>(new FakeFindingTriage());
            state = context.AddBunitPersistentComponentState();
            FluentTestContext.UseInteractiveServer(context);
            return context;
        }

        // Fluent's context with the page's services and the triage's: the queries, a clock at Now, and the triage and the toasts'
        // service the test holds. The page draws its own Mark false positive dialog.
        private static BunitContext TriageContext(FakeFindingQueries queries, FakeFindingTriage triage, FakeNotificationService notifications)
        {
            BunitContext context = FluentTestContext.Create();
            context.Services.AddSingleton<IFindingQueries>(queries);
            context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
            context.Services.AddSingleton<ILogger<Findings>>(new FakeLogger<Findings>());
            context.Services.AddSingleton(new FindingsListAddress());
            context.Services.AddSingleton<IFindingTriage>(triage);
            // After Fluent's own, so the page gets this one
            context.Services.AddSingleton<INotificationService>(notifications);
            context.AddBunitPersistentComponentState();
            FluentTestContext.UseInteractiveServer(context);
            return context;
        }

        // PageContext's services with a navigation manager that holds the page's address updates back, as a circuit does
        // until the browser answers. Registered after bUnit's own, so the page and its query values both take it (Issue 4a
        // design, decision 11).
        private static BunitContext HeldPageContext(FakeFindingQueries queries, HeldNavigationManager navigation)
        {
            BunitContext context = FluentTestContext.Create();
            context.Services.AddSingleton<NavigationManager>(navigation);
            context.Services.AddSingleton<IFindingQueries>(queries);
            context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
            context.Services.AddSingleton<ILogger<Findings>>(new FakeLogger<Findings>());
            context.Services.AddSingleton(new FindingsListAddress());
            // The page draws its Mark false positive dialog, which takes the triage
            context.Services.AddSingleton<IFindingTriage>(new FakeFindingTriage());
            context.AddBunitPersistentComponentState();
            FluentTestContext.UseInteractiveServer(context);
            return context;
        }

        // Opens the page at this address, as the nav or a link does: the page takes its filters from the query string, which
        // bUnit supplies only from the address it is at
        private static IRenderedComponent<Findings> Open(BunitContext context, string address)
        {
            context.Services.GetRequiredService<NavigationManager>().NavigateTo(address);
            return context.Render<Findings>();
        }

        // Opens the page and waits until its first read shows this many rows
        private static IRenderedComponent<Findings> WhenRead(BunitContext context, string address, int rows)
        {
            IRenderedComponent<Findings> page = Open(context, address);
            page.WaitForState(() => Rows(page).Count == rows && page.FindAll(".fluent-skeleton").Count == 0);
            return page;
        }

        // Lets everything already queued on the page's dispatcher run, such as the rest of a read a test has just ended: the
        // dispatcher runs its work in order, so this empty work runs after it
        private static async Task AfterQueuedWorkAsync(BunitContext context)
        {
            await context.Renderer.Dispatcher.InvokeAsync(() => { });
        }

        // This many findings of ProblemApp, newest first, each its own Id
        private static FindingRow[] Rows(int count)
        {
            return Enumerable.Range(0, count)
                .Select(index => SampleFindings.Row(1000 - index, 4))
                .ToArray();
        }

        // This many repositories, each with its own name and Azure DevOps ID
        private static IReadOnlyList<RepositoryOption> RepositoryOptions(int count)
        {
            return Enumerable.Range(1, count)
                .Select(id => new RepositoryOption(id, new Guid(id, 0, 0, new byte[8]), "Kudos Wall", "Repository " + id))
                .ToList();
        }

        // Picks an option in the repository select as Fluent's dropdown reports it: by the id of the option chosen
        private static void Choose(IRenderedComponent<Findings> page, string label)
        {
            string id = page.FindAll("fluent-option").Single(option => TextOf(option) == label).Id!;
            page.Find("fluent-dropdown").TriggerEvent("ondropdownchange", new DropdownEventArgs { SelectedOptions = id });
        }

        private static void Press(IReadOnlyList<IElement> buttons, string label)
        {
            buttons.Single(button => TextOf(button) == label).Click();
        }

        // Types into the search box as the browser reports it: Fluent's immediate input raises its own event with the text, once
        // the browser has waited out the 400 ms after the last key (ImmediateDelay), which no test waits for
        private static void Type(IRenderedComponent<Findings> page, string text)
        {
            page.Find("fluent-text-input").TriggerEvent("ontextimmediate", new ChangeEventArgs { Value = text });
        }

        private static void NextPage(IRenderedComponent<Findings> page)
        {
            page.Find(".fluent-paginator fluent-button[title='Go to next page']").Click();
        }

        private static string PaginatorText(IRenderedComponent<Findings> page)
        {
            return page.FindAll(".fluent-paginator .pagination-text").Select(TextOf).SingleOrDefault() ?? string.Empty;
        }

        // The last address the page wrote, as bUnit's navigation manager keeps it: replacing an entry takes the last one off
        private static NavigationHistory LastNavigation(BunitContext context)
        {
            return context.Services.GetRequiredService<BunitNavigationManager>().History.First();
        }

        private static string PathAndQuery(NavigationHistory navigation)
        {
            return new Uri(new Uri("http://localhost/"), navigation.Uri).PathAndQuery;
        }

        private static IReadOnlyList<IElement> SeverityChips(IRenderedComponent<Findings> page)
        {
            return page.FindAll(".severity-chips fluent-toggle-button").ToList();
        }

        private static IReadOnlyList<IElement> TypeChips(IRenderedComponent<Findings> page)
        {
            return page.FindAll(".type-chips fluent-toggle-button").ToList();
        }

        private static IReadOnlyList<IElement> StatusButtons(IRenderedComponent<Findings> page)
        {
            return page.FindAll(".status-buttons fluent-toggle-button").ToList();
        }

        private static IReadOnlyList<string> Pressed(IReadOnlyList<IElement> buttons)
        {
            return buttons.Where(button => button.HasAttribute("pressed")).Select(TextOf).ToList();
        }

        private static IReadOnlyList<string> Options(IRenderedComponent<Findings> page)
        {
            return page.FindAll("fluent-option").Select(TextOf).ToList();
        }

        private static string SelectedOption(IRenderedComponent<Findings> page)
        {
            return string.Join(", ", page.FindAll("fluent-option[selected]").Select(TextOf));
        }

        private static IReadOnlyList<IElement> Rows(IRenderedComponent<Findings> page)
        {
            return page.FindAll("tbody tr").ToList();
        }

        // The Finding cell's link of the only row
        private static IElement FindingLink(IRenderedComponent<Findings> page)
        {
            return Rows(page).Single().QuerySelector("a.finding-link")!;
        }

        // The events whose browser default a link's handlers prevent, as bUnit draws them: a link whose click or key is
        // prevented is no longer followed by the browser
        internal static IReadOnlyList<string> LinkDefaultsPrevented(IElement link)
        {
            return link.Attributes
                .Select(attribute => attribute.Name)
                .Where(name => name.EndsWith(":preventdefault", StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        // The Mark false positive button of the row at this index, or null when the row has none
        private static IElement? MarkButton(IRenderedComponent<Findings> page, int index)
        {
            return Rows(page)[index].QuerySelectorAll("td")[7].QuerySelector("fluent-button");
        }

        // The Reopen button of the row at this index, or null when the row has none: the Actions cell holds one button, the one
        // its state calls for
        private static IElement? ReopenButton(IRenderedComponent<Findings> page, int index)
        {
            IElement? button = MarkButton(page, index);
            return button is not null && TextOf(button) == "Reopen" ? button : null;
        }

        // Marks the row at this index false positive through the dialog, and waits until the dialog has gone
        private static void MarkFrom(IRenderedComponent<Findings> page, int index)
        {
            MarkButton(page, index)!.Click();
            page.WaitForState(() => MarkFalsePositiveDialogDriver.IsOpen(page));
            MarkFalsePositiveDialogDriver.ConfirmWith(page, "Only runs against the test database");
            page.WaitForState(() => !MarkFalsePositiveDialogDriver.IsOpen(page));
        }

        // The Status badge of the row at this index
        private static string StatusOf(IRenderedComponent<Findings> page, int index)
        {
            return TextOf(Rows(page)[index].QuerySelectorAll("td")[6].QuerySelector("fluent-badge")!);
        }

        private static IReadOnlyList<string> Names(IRenderedComponent<Findings> page)
        {
            return Rows(page).Select(row => row.QuerySelector(".name")!.TextContent).ToList();
        }

        // The Severity badge of every row
        private static IReadOnlyList<string> Badges(IRenderedComponent<Findings> page)
        {
            return Rows(page).Select(row => TextOf(row.QuerySelectorAll("td")[0].QuerySelector("fluent-badge")!)).ToList();
        }

        // Each row's line under the repository's name, by the name's tooltip, which holds the Azure DevOps ID
        private static IReadOnlyDictionary<string, string> ProjectLines(IRenderedComponent<Findings> page)
        {
            return Rows(page)
                .Select(row => row.QuerySelector(".name")!)
                .ToDictionary(name => TooltipOf(page, name), name => name.ParentElement!.QuerySelector(".project")!.TextContent);
        }

        // The text of the tooltip anchored on an element
        private static string TooltipOf(IRenderedComponent<Findings> page, IElement anchor)
        {
            return TextOf(page.Find($"fluent-tooltip[anchor='{anchor.Id}']"));
        }

        // Text as a person reads it: entities decoded, runs of spaces and line breaks as one space
        private static string TextOf(IRenderedComponent<Findings> page)
        {
            return Regex.Replace(string.Join(" ", page.Nodes.Select(node => node.TextContent)), @"\s+", " ").Trim();
        }

        private static string TextOf(IElement element)
        {
            return Regex.Replace(element.TextContent, @"\s+", " ").Trim();
        }
    }
}
