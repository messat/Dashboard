using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Dashboard.Components.Pages;
using Dashboard.Data;
using Dashboard.Queue;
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
    // The Repositories page (#87) and its Scan now button (#90): its states, each column, the search, the re-read every 10
    // seconds and Requested's 2 minutes on a fake clock (Issue 3 design, decisions 1 to 6, 9, 9a, 11 to 15, 21, 25 to 27,
    // 29 and The page's re-read)
    [TestFixture]
    public class RepositoriesTests
    {
        // The same "now" as RelativeTimeTests, so the plan's texts hold: a run 7 h old started at 05:00
        private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 10, 14, 12, 0, 0, TimeSpan.Zero);

        private static readonly LatestScan CompletedAtFive = new LatestScan(40, ScanRunStatus.Completed, new DateTime(2026, 10, 14, 5, 0, 0, DateTimeKind.Utc));

        private const string ReadFailedText = "Can't read the scan database right now. The error is in the log. Trying again every 10 seconds.";

        [Test]
        public void Render_ShowsTheHeader()
        {
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries()), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Find("h1").TextContent, Is.EqualTo("Repositories"));
                    Assert.That(page.Find(".subtitle").TextContent, Is.EqualTo("Every repository the scanner has seen, its last scan and what is still open. Click a row to see its findings."));
                    Assert.That(page.Find("fluent-text-input").GetAttribute("placeholder"), Is.EqualTo("Search repositories"));
                    Assert.That(page.Find("fluent-text-input").GetAttribute("type"), Is.EqualTo("search"));
                }
            }
        }

        // RepositoriesLoading.dc.html: the header row stays, with six skeleton rows under it and no data (decision 26).
        // v5's FluentSkeleton renders as div.fluent-skeleton.
        [Test]
        public void Render_WhileReading_SaysSo()
        {
            TaskCompletionSource<IReadOnlyList<RepositorySummary>> read = new TaskCompletionSource<IReadOnlyList<RepositorySummary>>();
            using (BunitContext context = PageContext(new FakeRepositoryListQueries(() => read.Task), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Find(".count").TextContent, Is.EqualTo("Reading the scan database"));
                    Assert.That(page.FindAll("thead th").Select(TextOf), Is.EqualTo(new[] { "Repository", "Default branch", "Last scan", "Open findings", "Scan now" }));
                    Assert.That(Rows(page), Has.Count.EqualTo(6));
                    Assert.That(Rows(page), Has.All.Matches<IElement>(row => row.QuerySelectorAll("td").Length == 5
                        && row.QuerySelectorAll("td").All(cell => cell.QuerySelector(".fluent-skeleton") is not null && TextOf(cell).Length == 0)));
                    Assert.That(page.FindAll(".name, fluent-badge"), Is.Empty);
                    Assert.That(page.Find(".grid").GetAttribute("aria-busy"), Is.EqualTo("true"));
                }

                read.SetResult(SampleRepositories.Summaries());
            }
        }

        [Test]
        public void Render_WithNoRepositories_ShowsTheEmptyText()
        {
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(Array.Empty<RepositorySummary>()), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(page), Does.Contain("The scanner adds a repository the first time it scans it. Scan now appears on each row once a repository is here."));
                        Assert.That(page.Find(".count").TextContent, Is.EqualTo("0 repositories"));
                        Assert.That(page.FindAll("table"), Is.Empty);
                    }
                });
            }
        }

        [Test]
        public void Render_WhenTheReadFails_ShowsTheErrorAndLogsOnce()
        {
            InvalidOperationException failure = new InvalidOperationException("The database went away");
            using (BunitContext context = PageContext(new FakeRepositoryListQueries(() => throw failure), out _, out FakeLogger<Repositories> logger, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(page.Find("fluent-message-bar")), Does.Contain(ReadFailedText));
                        Assert.That(page.Find("fluent-message-bar").GetAttribute("intent"), Is.EqualTo("error"));
                        Assert.That(page.FindAll("table"), Is.Empty);
                        Assert.That(logger.Collector.Count, Is.EqualTo(1));
                        Assert.That(logger.LatestRecord.Level, Is.EqualTo(LogLevel.Error));
                        Assert.That(logger.LatestRecord.Message, Is.EqualTo("Could not read the scan database for the Repositories page"));
                        Assert.That(logger.LatestRecord.Exception, Is.SameAs(failure));
                    }
                });
            }
        }

        [Test]
        public void Render_ShowsEachColumn()
        {
            RepositorySummary problemApp = SampleRepositories.Summary(SampleRepositories.WithId(4), CompletedAtFive, openCritical: 2, openHigh: 5);
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(new[] { problemApp }), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                page.WaitForAssertion(() =>
                {
                    IElement[] headers = page.FindAll("thead th").ToArray();
                    IElement[] cells = Rows(page).Single().QuerySelectorAll("td").ToArray();
                    IElement name = cells[0].QuerySelector(".name")!;
                    IElement time = cells[2].QuerySelector(".time")!;
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(headers.Select(TextOf), Is.EqualTo(new[] { "Repository", "Default branch", "Last scan", "Open findings", "Scan now" }));
                        Assert.That(name.TextContent, Is.EqualTo("ProblemApp"));
                        Assert.That(cells[0].QuerySelector(".project")?.TextContent, Is.EqualTo("Kudos Wall"));
                        Assert.That(TooltipOf(page, name), Is.EqualTo("Azure DevOps ID a10aaa4b-2a48-403e-81dd-8724f07b3f85"));
                        Assert.That(TextOf(cells[1]), Is.EqualTo("main"));
                        Assert.That(TextOf(cells[2].QuerySelector("fluent-badge")!), Is.EqualTo("Completed"));
                        Assert.That(time.TextContent, Is.EqualTo("7 h ago"));
                        Assert.That(TooltipOf(page, time), Is.EqualTo("2026-10-14 05:00 UTC"));
                        Assert.That(TextOf(cells[3]), Is.EqualTo("2 Critical · 5 High"));
                        Assert.That(cells[3].QuerySelectorAll("fluent-badge").Select(TextOf), Is.EqualTo(new[] { "2 Critical", "5 High" }));
                        Assert.That(TextOf(cells[4]), Is.EqualTo("Scan now"));
                    }
                });
            }
        }

        // Every severity with a count, in severity order, each its own badge in its colour (decision 29)
        [Test]
        public void Render_OpenFindings_ComeInSeverityOrderWithZerosLeftOut()
        {
            RepositorySummary row = SampleRepositories.Summary(SampleRepositories.WithId(4), CompletedAtFive, openCritical: 1, openHigh: 0, openMedium: 3, openLow: 4);
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(new[] { row }), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                page.WaitForAssertion(() =>
                {
                    IElement cell = Rows(page).Single().QuerySelectorAll("td")[3];
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(cell), Is.EqualTo("1 Critical · 3 Medium · 4 Low"));
                        Assert.That(cell.QuerySelectorAll("fluent-badge").Select(badge => badge.ClassName), Is.EqualTo(new[] { "severity-critical", "severity-medium", "severity-low" }));
                    }
                });
            }
        }

        [Test]
        public void Render_ARunningScan_ReadsStarted()
        {
            LatestScan running = new LatestScan(41, ScanRunStatus.Running, new DateTime(2026, 10, 14, 11, 29, 0, DateTimeKind.Utc));
            RepositorySummary row = SampleRepositories.Summary(SampleRepositories.WithId(1), running);
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(new[] { row }), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                page.WaitForAssertion(() =>
                {
                    IElement cell = Rows(page).Single().QuerySelectorAll("td")[2];
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(cell.QuerySelector("fluent-badge")!), Is.EqualTo("Running"));
                        Assert.That(cell.QuerySelector("fluent-badge")?.ClassName, Is.EqualTo("status-running"));
                        Assert.That(cell.QuerySelector("fluent-badge fluent-spinner"), Is.Not.Null);
                        Assert.That(cell.QuerySelector(".time")?.TextContent, Is.EqualTo("started 31 min ago"));
                        Assert.That(TooltipOf(page, cell.QuerySelector(".time")!), Is.EqualTo("2026-10-14 11:29 UTC"));
                    }
                });
            }
        }

        // Each finished status in its own badge, in Issue 2's status colours (decision 29)
        [TestCase(ScanRunStatus.Completed, "status-completed")]
        [TestCase(ScanRunStatus.PartiallyCompleted, "status-partially-completed")]
        [TestCase(ScanRunStatus.Failed, "status-failed")]
        public void Render_AFinishedScan_ShowsItsStatusBadge(ScanRunStatus status, string badgeClass)
        {
            RepositorySummary row = SampleRepositories.Summary(SampleRepositories.WithId(4), CompletedAtFive with { Status = status });
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(new[] { row }), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                page.WaitForAssertion(() =>
                {
                    IElement badge = Rows(page).Single().QuerySelectorAll("td")[2].QuerySelector("fluent-badge")!;
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(badge), Is.EqualTo(status.ToString()));
                        Assert.That(badge.ClassName, Is.EqualTo(badgeClass));
                        Assert.That(badge.QuerySelector("fluent-spinner"), Is.Null);
                    }
                });
            }
        }

        [Test]
        public void Render_NoRun_ReadsNeverScanned()
        {
            RepositorySummary row = SampleRepositories.Summary(SampleRepositories.WithId(4), latestScan: null);
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(new[] { row }), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                page.WaitForAssertion(() =>
                {
                    IElement cell = Rows(page).Single().QuerySelectorAll("td")[2];
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(cell), Is.EqualTo("Never scanned"));
                        Assert.That(cell.QuerySelector("fluent-badge"), Is.Null);
                    }
                });
            }
        }

        [Test]
        public void Render_NoOpenFindings_SaysSo()
        {
            RepositorySummary row = SampleRepositories.Summary(SampleRepositories.WithId(4), CompletedAtFive);
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(new[] { row }), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                page.WaitForAssertion(() =>
                {
                    IElement cell = Rows(page).Single().QuerySelectorAll("td")[3];
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(cell), Is.EqualTo("No open findings"));
                        Assert.That(cell.QuerySelector("fluent-badge"), Is.Null);
                    }
                });
            }
        }

        // The project alone cannot tell the two victim-repo rows in Kudos Wall apart, so their ids' first 8 characters
        // follow it; a victim-repo in another project needs only its project (decision 14)
        [Test]
        public void Render_TwoRowsWithTheSameNameAndProject_ShowTheIdsStart()
        {
            RepositorySummary elsewhere = new RepositorySummary(7, Guid.Parse("8b7d41c2-0f3e-4a6b-b2d9-1c5e8f7a3d90"), "Sandbox", "victim-repo", "main", CompletedAtFive, 0, 0, 0, 0);
            List<RepositorySummary> rows = SampleRepositories.Summaries(CompletedAtFive).ToList();
            rows.Add(elsewhere);
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(rows), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                page.WaitForAssertion(() =>
                {
                    Dictionary<string, string> projectLines = Rows(page)
                        .Select(row => row.QuerySelector(".name")!)
                        .Where(name => name.TextContent == "victim-repo")
                        .ToDictionary(name => TooltipOf(page, name), name => name.ParentElement!.QuerySelector(".project")!.TextContent);
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(projectLines["Azure DevOps ID 36c582af-93e3-1074-ddb1-59e2d924a496"], Is.EqualTo("Kudos Wall · 36c582af"));
                        Assert.That(projectLines["Azure DevOps ID a94e21f6-edd0-4fa7-be1e-100495de6249"], Is.EqualTo("Kudos Wall · a94e21f6"));
                        Assert.That(projectLines["Azure DevOps ID 8b7d41c2-0f3e-4a6b-b2d9-1c5e8f7a3d90"], Is.EqualTo("Sandbox"));
                    }
                });
            }
        }

        // A local folder's row cannot be scanned on demand: listed and counted, with no button (decision 9a)
        [Test]
        public void Render_ALocalRow_ShowsLocalFolderAndNoButton()
        {
            RepositorySummary local = new RepositorySummary(7, Guid.Parse("5a0c6b1e-0000-4000-8000-000000000007"), Repository.LocalProjectName, "Dashboard", "local", CompletedAtFive, 0, 0, 0, 0);
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(new[] { local }), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                page.WaitForAssertion(() =>
                {
                    IElement row = Rows(page).Single();
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(row.QuerySelectorAll("td")[4]), Is.EqualTo("Local folder"));
                        Assert.That(row.QuerySelectorAll("button, fluent-button"), Is.Empty);
                        Assert.That(page.Find(".count").TextContent, Is.EqualTo("1 repository"));
                    }
                });
            }
        }

        // Findings exists now, so the row opens it: the name is a link to the repository's findings, as the subtitle says, and
        // is the only link in a row (Issue 5 design, decision 48; Issue 3 design, decision 11)
        [Test]
        public void Render_NamesLinkToTheirFindings()
        {
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(Rows(page), Has.Count.EqualTo(6));
                        Assert.That(page.Find(".subtitle").TextContent, Is.EqualTo("Every repository the scanner has seen, its last scan and what is still open. Click a row to see its findings."));
                        Assert.That(Rows(page).Select(row => (row.QuerySelector(".name")!.TextContent, row.QuerySelector(".name")!.TagName, row.QuerySelector(".name")!.GetAttribute("href"))), Is.EqualTo(new[]
                        {
                            ("DynamicsWorkbench", "A", "/findings?repo=5"),
                            ("Kudos-Wall", "A", "/findings?repo=3"),
                            ("Power Platform ALM", "A", "/findings?repo=2"),
                            ("ProblemApp", "A", "/findings?repo=4"),
                            ("victim-repo", "A", "/findings?repo=6"),
                            ("victim-repo", "A", "/findings?repo=1")
                        }));
                        Assert.That(page.Find("table").QuerySelectorAll("a"), Has.Count.EqualTo(6));
                    }
                });
            }
        }

        // A click anywhere on a row opens the repository's findings, filtered to it (decision 48)
        [Test]
        public void RowClick_OpensTheRepositorysFindings()
        {
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);

                RowOf(page, 3)!.Click();

                Assert.That(context.Services.GetRequiredService<NavigationManager>().Uri, Is.EqualTo("http://localhost/findings?repo=3"));
            }
        }

        // Scan now is a button in the row, and a click on it sends the scan and nothing more: it must not also open the
        // findings (decision 48)
        [Test]
        public void ScanNow_Click_DoesNotOpenTheRow()
        {
            FakeScanNow scanNow = new FakeScanNow();
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), scanNow, new FakeNotificationService(), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);
                string before = context.Services.GetRequiredService<NavigationManager>().Uri;

                ButtonOf(page, 4)!.Click();
                WaitForButton(page, 4, "Requested");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(scanNow.Requests, Is.EqualTo(new[] { 4 }));
                    Assert.That(context.Services.GetRequiredService<NavigationManager>().Uri, Is.EqualTo(before));
                }
            }
        }

        // The name's link leaves the row's click to the browser: a click on it must not also run the row's, which would
        // open the findings in this tab as well as in the new one a Ctrl-click opens (decision 48)
        [Test]
        public void Name_Click_DoesNotAlsoRunTheRowsClick()
        {
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);
                string before = context.Services.GetRequiredService<NavigationManager>().Uri;

                page.Find("#repository-3-name").Click();

                Assert.That(context.Services.GetRequiredService<NavigationManager>().Uri, Is.EqualTo(before));
            }
        }

        // Enter, or the keypad's Enter, on the focused name: the browser follows the link, and Fluent's row hears the same key,
        // which it takes as a click on the row, so plain Enter opened the findings twice, and Ctrl or Shift with Enter opened
        // them in a new tab and moved this one too. The key stops at the link, so the row adds no navigation, and the link is
        // left a plain link for the browser to follow, neither its click nor its key prevented (decision 48).
        [TestCase("Enter")]
        [TestCase("NumpadEnter")]
        public void Name_Enter_IsTheLinksAndDoesNotRunTheRowsClick(string code)
        {
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);
                BunitNavigationManager navigation = context.Services.GetRequiredService<BunitNavigationManager>();
                int navigations = navigation.History.Count;

                page.Find("#repository-3-name").KeyDown(new KeyboardEventArgs { Key = "Enter", Code = code });
                // The browser clicks a focused link when Enter goes down on it, and follows it itself
                page.Find("#repository-3-name").Click();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(navigation.History, Has.Count.EqualTo(navigations), "The row's click added a navigation");
                    Assert.That(page.Find("#repository-3-name").GetAttribute("href"), Is.EqualTo("/findings?repo=3"));
                    Assert.That(FindingsTests.LinkDefaultsPrevented(page.Find("#repository-3-name")), Is.Empty);
                }
            }
        }

        [Test]
        public void Search_ByName_FiltersAndCounts()
        {
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();
                page.WaitForAssertion(() => Assert.That(Rows(page), Has.Count.EqualTo(6)));

                Search(page, "vic");

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(Names(page), Is.EqualTo(new[] { "victim-repo", "victim-repo" }));
                        Assert.That(page.Find(".count").TextContent, Is.EqualTo("2 of 6 repositories"));
                    }
                });
            }
        }

        [Test]
        public void Search_ByProjectIgnoringCase_Filters()
        {
            List<RepositorySummary> rows = SampleRepositories.Summaries(CompletedAtFive).ToList();
            rows.Add(new RepositorySummary(7, Guid.Parse("5a0c6b1e-0000-4000-8000-000000000007"), Repository.LocalProjectName, "scratch", "local", CompletedAtFive, 0, 0, 0, 0));
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(rows), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();
                page.WaitForAssertion(() => Assert.That(Rows(page), Has.Count.EqualTo(7)));

                Search(page, "kudos");

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(Names(page), Has.None.EqualTo("scratch"));
                        Assert.That(Rows(page), Has.Count.EqualTo(6));
                        Assert.That(page.Find(".count").TextContent, Is.EqualTo("6 of 7 repositories"));
                    }
                });
            }
        }

        // An empty grid would look like a broken read: the page says nothing matched (Issue 3 plan, Review Focus 2)
        [Test]
        public void Search_MatchingNothing_SaysSo()
        {
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();
                page.WaitForAssertion(() => Assert.That(Rows(page), Has.Count.EqualTo(6)));

                Search(page, "zz");

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(page), Does.Contain("No repositories match \"zz\"."));
                        Assert.That(page.FindAll("table"), Is.Empty);
                        Assert.That(page.Find(".count").TextContent, Is.EqualTo("0 of 6 repositories"));
                    }
                });
            }
        }

        [Test]
        public void Render_Unfiltered_CountsAll()
        {
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                page.WaitForAssertion(() => Assert.That(page.Find(".count").TextContent, Is.EqualTo("6 repositories")));
            }

            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(new[] { SampleRepositories.Summaries(CompletedAtFive)[0] }), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                page.WaitForAssertion(() => Assert.That(page.Find(".count").TextContent, Is.EqualTo("1 repository")));
            }
        }

        // People stay and watch a scan finish: the page reads again every 10 seconds (decision 2)
        [Test]
        public void ReRead_AfterTenSeconds_ReadsAgainAndUpdates()
        {
            LatestScan running = new LatestScan(41, ScanRunStatus.Running, new DateTime(2026, 10, 14, 11, 59, 0, DateTimeKind.Utc));
            FakeRepositoryListQueries queries = new FakeRepositoryListQueries(
                () => Task.FromResult(SampleRepositories.Summaries(CompletedAtFive)),
                () => Task.FromResult(SampleRepositories.Summaries(running)));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();
                page.WaitForAssertion(() => Assert.That(Badges(page), Has.All.EqualTo("Completed")));

                clock.Advance(TimeSpan.FromSeconds(9));
                Assert.That(queries.ListCalls, Is.EqualTo(1));
                clock.Advance(TimeSpan.FromSeconds(1));

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(queries.ListCalls, Is.EqualTo(2));
                        Assert.That(Badges(page), Has.Count.EqualTo(6).And.All.EqualTo("Running"));
                    }
                });
            }
        }

        // The filter survives each re-read (decision 12)
        [Test]
        public void ReRead_KeepsTheSearch()
        {
            FakeRepositoryListQueries queries = FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();
                page.WaitForAssertion(() => Assert.That(Rows(page), Has.Count.EqualTo(6)));
                Search(page, "vic");
                page.WaitForAssertion(() => Assert.That(Rows(page), Has.Count.EqualTo(2)));

                clock.Advance(Repositories.ReReadInterval);

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(queries.ListCalls, Is.EqualTo(2));
                        Assert.That(Names(page), Is.EqualTo(new[] { "victim-repo", "victim-repo" }));
                        Assert.That(page.Find(".count").TextContent, Is.EqualTo("2 of 6 repositories"));
                        Assert.That(page.Find("fluent-text-input").GetAttribute("value"), Is.EqualTo("vic"));
                    }
                });
            }
        }

        // A tick that comes while the last read is still running is skipped, not queued (The page's re-read)
        [Test]
        public void ReRead_WhileTheLastIsStillReading_IsSkipped()
        {
            TaskCompletionSource<IReadOnlyList<RepositorySummary>> slow = new TaskCompletionSource<IReadOnlyList<RepositorySummary>>(TaskCreationOptions.RunContinuationsAsynchronously);
            FakeRepositoryListQueries queries = new FakeRepositoryListQueries(
                () => Task.FromResult(SampleRepositories.Summaries(CompletedAtFive)),
                () => slow.Task,
                () => Task.FromResult(SampleRepositories.Summaries(CompletedAtFive)));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();
                page.WaitForAssertion(() => Assert.That(Rows(page), Has.Count.EqualTo(6)));

                clock.Advance(Repositories.ReReadInterval);
                page.WaitForState(() => queries.ListCalls == 2);
                clock.Advance(Repositories.ReReadInterval);
                clock.Advance(Repositories.ReReadInterval);
                Assert.That(queries.ListCalls, Is.EqualTo(2));

                // The slow read answers with five rows, not the six already drawn, so waiting for five really waits for the
                // slow read to be drawn (Issue 4a design, decision 7)
                slow.SetResult(SampleRepositories.Summaries(CompletedAtFive).Take(5).ToList());
                page.WaitForState(() => Rows(page).Count == 5);
                Assert.That(queries.ListCalls, Is.EqualTo(2), "The ticks during the slow read were queued");

                clock.Advance(Repositories.ReReadInterval);
                page.WaitForState(() => queries.ListCalls == 3);
            }
        }

        // Stale rows with a clear warning beat a blank page, and one outage is one Error line (decision 25)
        [Test]
        public void ReRead_WhenItFails_KeepsTheRowsShowsTheBarAndLogsOnce()
        {
            FakeRepositoryListQueries queries = new FakeRepositoryListQueries(
                () => Task.FromResult(SampleRepositories.Summaries(CompletedAtFive)),
                () => throw new InvalidOperationException("The database went away"));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<Repositories> logger, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();
                page.WaitForAssertion(() => Assert.That(Rows(page), Has.Count.EqualTo(6)));

                clock.Advance(Repositories.ReReadInterval);
                page.WaitForAssertion(() => Assert.That(page.FindAll("fluent-message-bar"), Has.Count.EqualTo(1)));
                clock.Advance(Repositories.ReReadInterval);
                page.WaitForState(() => queries.ListCalls == 3);

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(page.Find("fluent-message-bar")), Does.Contain(ReadFailedText));
                        Assert.That(Rows(page), Has.Count.EqualTo(6));
                        Assert.That(page.Find(".count").TextContent, Is.EqualTo("6 repositories"));
                        Assert.That(logger.Collector.Count, Is.EqualTo(1));
                        Assert.That(logger.LatestRecord.Level, Is.EqualTo(LogLevel.Error));
                        Assert.That(logger.LatestRecord.Message, Is.EqualTo("Could not read the scan database for the Repositories page"));
                    }
                });
            }
        }

        [Test]
        public void ReRead_WhenItReadsAgain_RemovesTheBarAndLogsOnce()
        {
            FakeRepositoryListQueries queries = new FakeRepositoryListQueries(
                () => Task.FromResult(SampleRepositories.Summaries(CompletedAtFive)),
                () => throw new InvalidOperationException("The database went away"),
                () => Task.FromResult(SampleRepositories.Summaries(CompletedAtFive)));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<Repositories> logger, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();
                page.WaitForAssertion(() => Assert.That(Rows(page), Has.Count.EqualTo(6)));
                clock.Advance(Repositories.ReReadInterval);
                page.WaitForAssertion(() => Assert.That(page.FindAll("fluent-message-bar"), Has.Count.EqualTo(1)));

                clock.Advance(Repositories.ReReadInterval);
                page.WaitForAssertion(() => Assert.That(page.FindAll("fluent-message-bar"), Is.Empty));
                clock.Advance(Repositories.ReReadInterval);
                page.WaitForState(() => queries.ListCalls == 4);

                page.WaitForAssertion(() =>
                {
                    IReadOnlyList<FakeLogRecord> records = logger.Collector.GetSnapshot();
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(records.Select(record => record.Level), Is.EqualTo(new[] { LogLevel.Error, LogLevel.Information }));
                        Assert.That(records[1].Message, Is.EqualTo("The Repositories page can read the scan database again"));
                        Assert.That(Rows(page), Has.Count.EqualTo(6));
                    }
                });
            }
        }

        // The timer runs whether or not the first read succeeded, and the grid appears when a read does (decision 25)
        [Test]
        public void ReRead_AfterAFailedFirstRead_ShowsTheGridWhenItSucceeds()
        {
            FakeRepositoryListQueries queries = new FakeRepositoryListQueries(
                () => throw new InvalidOperationException("The database went away"),
                () => Task.FromResult(SampleRepositories.Summaries(CompletedAtFive)));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();
                page.WaitForAssertion(() => Assert.That(page.FindAll("fluent-message-bar"), Has.Count.EqualTo(1)));

                clock.Advance(Repositories.ReReadInterval);

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(Rows(page), Has.Count.EqualTo(6));
                        Assert.That(page.FindAll("fluent-message-bar"), Is.Empty);
                    }
                });
            }
        }

        // Prerendering read and persisted the rows; the interactive render uses them, so a page view reads once (The
        // page's re-read)
        [Test]
        public void Render_AfterPrerendering_UsesThePersistedRows()
        {
            FakeRepositoryListQueries queries = FakeRepositoryListQueries.Returning(Array.Empty<RepositorySummary>());
            using (BunitContext context = PageContext(queries, out _, out _, out BunitPersistentComponentState state))
            {
                state.Persist(Repositories.PersistedStateKey, new Repositories.PersistedState(SampleRepositories.Summaries(CompletedAtFive), ReadFailed: false));

                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Rows(page), Has.Count.EqualTo(6));
                    Assert.That(queries.ListCalls, Is.Zero);
                }
            }
        }

        // Rows restored from prerendering get the twins' ids too, as rows the page read itself do: the two victim-repo rows
        // in Kudos Wall show the start of their Azure DevOps IDs and ProblemApp shows its project alone, so the restore
        // must work the twins out as a read does (Issue 4a design, decision 12)
        [Test]
        public void Render_AfterPrerendering_KeepsTheTwinsProjectLines()
        {
            FakeRepositoryListQueries queries = FakeRepositoryListQueries.Returning(Array.Empty<RepositorySummary>());
            using (BunitContext context = PageContext(queries, out _, out _, out BunitPersistentComponentState state))
            {
                state.Persist(Repositories.PersistedStateKey, new Repositories.PersistedState(SampleRepositories.Summaries(CompletedAtFive), ReadFailed: false));

                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.ListCalls, Is.Zero);
                    Assert.That(RowOf(page, 6)?.QuerySelector(".project")?.TextContent, Is.EqualTo("Kudos Wall · 36c582af"));
                    Assert.That(RowOf(page, 1)?.QuerySelector(".project")?.TextContent, Is.EqualTo("Kudos Wall · a94e21f6"));
                    Assert.That(RowOf(page, 4)?.QuerySelector(".project")?.TextContent, Is.EqualTo("Kudos Wall"));
                }
            }
        }

        // A failure found while prerendering is shown and already logged; the timer tries again (decision 25)
        [Test]
        public void Render_AfterAFailedPrerender_ShowsTheErrorWithoutReadingOrLogging()
        {
            FakeRepositoryListQueries queries = FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<Repositories> logger, out BunitPersistentComponentState state))
            {
                state.Persist(Repositories.PersistedStateKey, new Repositories.PersistedState(Rows: null, ReadFailed: true));

                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("fluent-message-bar")), Does.Contain(ReadFailedText));
                    Assert.That(queries.ListCalls, Is.Zero);
                    Assert.That(logger.Collector.Count, Is.Zero);
                }

                clock.Advance(Repositories.ReReadInterval);

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(Rows(page), Has.Count.EqualTo(6));
                        Assert.That(logger.LatestRecord.Message, Is.EqualTo("The Repositories page can read the scan database again"));
                    }
                });
            }
        }

        [Test]
        public void Render_WhenPersistingSavesTheRows()
        {
            IReadOnlyList<RepositorySummary> rows = SampleRepositories.Summaries(CompletedAtFive, openCritical: 2);
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(rows), out _, out _, out BunitPersistentComponentState state))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();
                page.WaitForAssertion(() => Assert.That(Rows(page), Has.Count.EqualTo(6)));

                state.TriggerOnPersisting();

                bool found = state.TryTake(Repositories.PersistedStateKey, out Repositories.PersistedState? saved);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(found, Is.True);
                    Assert.That(saved?.Rows, Is.EqualTo(rows));
                    Assert.That(saved?.ReadFailed, Is.False);
                }
            }
        }

        // Scan now in each of its states: enabled when the latest run is not Running, including a repository never
        // scanned; Running, disabled with the ring; and no button on a local folder's row (decisions 9 and 9a)
        [Test]
        public void Button_ForEachState_ShowsItsLabel()
        {
            LatestScan running = new LatestScan(41, ScanRunStatus.Running, new DateTime(2026, 10, 14, 11, 29, 0, DateTimeKind.Utc));
            RepositorySummary[] rows =
            {
                SampleRepositories.Summary(SampleRepositories.WithId(5), CompletedAtFive),
                SampleRepositories.Summary(SampleRepositories.WithId(2), latestScan: null),
                SampleRepositories.Summary(SampleRepositories.WithId(4), running),
                new RepositorySummary(7, Guid.Parse("5a0c6b1e-0000-4000-8000-000000000007"), Repository.LocalProjectName, "scratch", "local", CompletedAtFive, 0, 0, 0, 0)
            };
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(rows), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();
                page.WaitForState(() => Rows(page).Count == 4);

                IElement completed = ButtonOf(page, 5)!;
                IElement neverScanned = ButtonOf(page, 2)!;
                IElement runningButton = ButtonOf(page, 4)!;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(completed), Is.EqualTo("Scan now"));
                    Assert.That(IsDisabled(completed), Is.False);
                    Assert.That(completed.GetAttribute("appearance"), Is.EqualTo("outline"));
                    Assert.That(completed.QuerySelector("fluent-spinner"), Is.Null);
                    Assert.That(TextOf(neverScanned), Is.EqualTo("Scan now"));
                    Assert.That(IsDisabled(neverScanned), Is.False);
                    Assert.That(TextOf(runningButton), Is.EqualTo("Running"));
                    Assert.That(IsDisabled(runningButton), Is.True);
                    Assert.That(runningButton.QuerySelector("fluent-spinner"), Is.Not.Null);
                    Assert.That(ButtonOf(page, 7), Is.Null);
                    Assert.That(TextOf(RowOf(page, 7)!.QuerySelectorAll("td")[4]), Is.EqualTo("Local folder"));
                }
            }
        }

        // The column's name is for screen readers only, as Repositories.dc.html draws it, in the loading grid too
        [Test]
        public void Render_TheScanNowHeader_IsVisuallyHidden()
        {
            TaskCompletionSource<IReadOnlyList<RepositorySummary>> read = new TaskCompletionSource<IReadOnlyList<RepositorySummary>>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (BunitContext context = PageContext(new FakeRepositoryListQueries(() => read.Task), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();
                string? whileLoading = page.FindAll("thead th")[4].QuerySelector(".visually-hidden")?.TextContent;

                read.SetResult(SampleRepositories.Summaries(CompletedAtFive));
                page.WaitForState(() => Rows(page).Count == 6 && ButtonOf(page, 4) is not null);

                IElement header = page.FindAll("thead th")[4];
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(whileLoading, Is.EqualTo("Scan now"));
                    Assert.That(TextOf(header), Is.EqualTo("Scan now"));
                    Assert.That(header.QuerySelector(".visually-hidden")?.TextContent, Is.EqualTo("Scan now"));
                }
            }
        }

        // While the send is in flight the button reads Sending, disabled, with the ring (decision 9)
        [Test]
        public void Click_WhileSending_ShowsSendingDisabled()
        {
            FakeScanNow scanNow = new FakeScanNow();
            TaskCompletionSource<ScanNowOutcome> hold = scanNow.Hold(4);
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), scanNow, new FakeNotificationService(), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);

                ButtonOf(page, 4)!.Click();
                WaitForButton(page, 4, "Sending");

                IElement button = ButtonOf(page, 4)!;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(IsDisabled(button), Is.True);
                    Assert.That(button.QuerySelector("fluent-spinner"), Is.Not.Null);
                    Assert.That(scanNow.Requests, Is.EqualTo(new[] { 4 }));
                }

                hold.SetResult(ScanNowOutcome.Sent);
                WaitForButton(page, 4, "Requested");
            }
        }

        // Enter on the focused Scan now: the browser presses the button, and Fluent's row hears the same key, which it takes as a
        // click on the row. The key stops at the button, so the scan is requested and the repository's findings are not opened
        // (Issue 5 design, decision 48).
        [Test]
        public void ScanNow_Enter_SendsAndDoesNotOpenTheRow()
        {
            FakeScanNow scanNow = new FakeScanNow();
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), scanNow, new FakeNotificationService(), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);
                string before = context.Services.GetRequiredService<NavigationManager>().Uri;

                ButtonOf(page, 4)!.KeyDown(new KeyboardEventArgs { Key = "Enter", Code = "Enter" });
                // The browser presses a focused button when Enter goes down on it
                ButtonOf(page, 4)!.Click();
                WaitForButton(page, 4, "Requested");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(context.Services.GetRequiredService<NavigationManager>().Uri, Is.EqualTo(before));
                    Assert.That(scanNow.Requests, Is.EqualTo(new[] { 4 }));
                }
            }
        }

        // A sent request: the toast, and Requested in Last scan and on the button until the scan run appears (decisions 3
        // and 27)
        [Test]
        public void Click_WhenSent_ShowsTheToastAndRequested()
        {
            FakeScanNow scanNow = new FakeScanNow();
            FakeNotificationService notifications = new FakeNotificationService();
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), scanNow, notifications, out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);

                ButtonOf(page, 4)!.Click();
                WaitForButton(page, 4, "Requested");

                IElement lastScan = RowOf(page, 4)!.QuerySelectorAll("td")[2];
                IElement button = ButtonOf(page, 4)!;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(notifications.SuccessToasts, Is.EqualTo(new[] { "Scan requested for ProblemApp. Results appear after the next run." }));
                    Assert.That(TextOf(lastScan.QuerySelector("fluent-badge")!), Is.EqualTo("Requested"));
                    Assert.That(lastScan.QuerySelector("fluent-badge")?.ClassName, Is.EqualTo("status-requested"));
                    Assert.That(lastScan.QuerySelector(".time")?.TextContent, Is.EqualTo("just now"));
                    Assert.That(TooltipOf(page, lastScan.QuerySelector(".time")!), Is.EqualTo("2026-10-14 12:00 UTC"));
                    Assert.That(IsDisabled(button), Is.True);
                    Assert.That(button.QuerySelector("fluent-spinner"), Is.Null);
                    Assert.That(scanNow.Requests, Is.EqualTo(new[] { 4 }));
                    Assert.That(page.FindAll("fluent-message-bar"), Is.Empty);
                }
            }
        }

        // Requested ends when a re-read finds the scanner's run: here a new run, Running (decision 5)
        [Test]
        public void Requested_WhenTheScanRunAppears_ShowsRunning()
        {
            LatestScan scannersRun = new LatestScan(41, ScanRunStatus.Running, new DateTime(2026, 10, 14, 12, 0, 5, DateTimeKind.Utc));
            FakeRepositoryListQueries queries = new FakeRepositoryListQueries(
                () => Task.FromResult(SampleRepositories.Summaries(CompletedAtFive)),
                () => Task.FromResult(SampleRepositories.Summaries(scannersRun)));
            using (BunitContext context = PageContext(queries, new FakeScanNow(), new FakeNotificationService(), out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);
                ButtonOf(page, 4)!.Click();
                WaitForButton(page, 4, "Requested");

                clock.Advance(Repositories.ReReadInterval);
                WaitForButton(page, 4, "Running");

                IElement button = ButtonOf(page, 4)!;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(RowOf(page, 4)!.QuerySelectorAll("td")[2].QuerySelector("fluent-badge")!), Is.EqualTo("Running"));
                    Assert.That(IsDisabled(button), Is.True);
                    Assert.That(button.QuerySelector("fluent-spinner"), Is.Not.Null);
                }
            }
        }

        // After 2 minutes with no new run: the row back to the database's state, the button back, and an info bar, not an
        // error, since the request is still safe on the queue (decision 4)
        [Test]
        public void Requested_AfterTwoMinutes_ShowsTheInfoBarAndTheButtonAgain()
        {
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), new FakeScanNow(), new FakeNotificationService(), out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);
                ButtonOf(page, 4)!.Click();
                WaitForButton(page, 4, "Requested");

                // Ten seconds short of 2 minutes: still Requested, and the time since the click moves on
                clock.Advance(RequestedScans.GiveUpAfter - Repositories.ReReadInterval);
                page.WaitForState(() => RowOf(page, 4)?.QuerySelectorAll("td")[2].QuerySelector(".time")?.TextContent == "1 min ago");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(ButtonOf(page, 4)!), Is.EqualTo("Requested"));
                    Assert.That(page.FindAll("fluent-message-bar"), Is.Empty);
                }

                clock.Advance(Repositories.ReReadInterval);
                WaitForButton(page, 4, "Scan now");

                IElement lastScan = RowOf(page, 4)!.QuerySelectorAll("td")[2];
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.FindAll("fluent-message-bar"), Has.Count.EqualTo(1));
                    Assert.That(TextOf(page.Find("fluent-message-bar")), Does.Contain("The scan of ProblemApp hasn't started yet. The request is still queued and runs when the scanner is free."));
                    Assert.That(page.Find("fluent-message-bar").GetAttribute("intent"), Is.EqualTo("info"));
                    Assert.That(page.Find("fluent-message-bar").QuerySelector("fluent-button"), Is.Not.Null, "The bar cannot be dismissed");
                    Assert.That(TextOf(lastScan.QuerySelector("fluent-badge")!), Is.EqualTo("Completed"));
                    Assert.That(lastScan.QuerySelector(".time")?.TextContent, Is.EqualTo("7 h ago"));
                    Assert.That(IsDisabled(ButtonOf(page, 4)!), Is.False);
                }
            }
        }

        [Test]
        public void InfoBar_WhenDismissed_Goes()
        {
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), new FakeScanNow(), new FakeNotificationService(), out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);
                ButtonOf(page, 4)!.Click();
                WaitForButton(page, 4, "Requested");
                clock.Advance(RequestedScans.GiveUpAfter);
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);

                page.Find("fluent-message-bar fluent-button").Click();

                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 0);
            }
        }

        // One bar per repository that gave up, each naming its own (decision 4)
        [Test]
        public void Requested_TwoRowsGivingUp_ShowTwoBars()
        {
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), new FakeScanNow(), new FakeNotificationService(), out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);
                ButtonOf(page, 4)!.Click();
                WaitForButton(page, 4, "Requested");
                ButtonOf(page, 5)!.Click();
                WaitForButton(page, 5, "Requested");

                clock.Advance(RequestedScans.GiveUpAfter);
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 2);

                IReadOnlyList<string> bars = page.FindAll("fluent-message-bar").Select(TextOf).ToList();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(bars, Has.One.Contains("The scan of ProblemApp hasn't started yet."));
                    Assert.That(bars, Has.One.Contains("The scan of DynamicsWorkbench hasn't started yet."));
                }
            }
        }

        // One bar per repository: a new request takes its bar away, since the bar speaks of the last one, and giving up
        // again brings back one bar, not two (decision 4)
        [Test]
        public void InfoBar_PerRepository_IsOneAndGoesWithANewRequest()
        {
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), new FakeScanNow(), new FakeNotificationService(), out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);
                for (int request = 0; request < 2; request++)
                {
                    ButtonOf(page, 4)!.Click();
                    WaitForButton(page, 4, "Requested");
                    clock.Advance(RequestedScans.GiveUpAfter);
                    WaitForButton(page, 4, "Scan now");
                }

                int barsAfterTwo = page.FindAll("fluent-message-bar").Count;
                ButtonOf(page, 4)!.Click();
                WaitForButton(page, 4, "Requested");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(barsAfterTwo, Is.EqualTo(1));
                    Assert.That(page.FindAll("fluent-message-bar"), Is.Empty);
                }
            }
        }

        // A failed send: the bar above the grid, the row as it was with no Requested, and no toast. ScanNow logged the
        // reason, so the page logs nothing more (decision 21)
        [Test]
        public void Click_WhenNotSent_ShowsTheFailedBarAndNoRequested()
        {
            FakeScanNow scanNow = new FakeScanNow { Outcome = ScanNowOutcome.NotSent };
            FakeNotificationService notifications = new FakeNotificationService();
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), scanNow, notifications, out _, out FakeLogger<Repositories> logger, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);

                ButtonOf(page, 4)!.Click();
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);

                IElement lastScan = RowOf(page, 4)!.QuerySelectorAll("td")[2];
                IElement button = ButtonOf(page, 4)!;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("fluent-message-bar")), Does.Contain("Couldn't send the scan request. The error is in the log."));
                    Assert.That(page.Find("fluent-message-bar").GetAttribute("intent"), Is.EqualTo("error"));
                    Assert.That(page.Find("fluent-message-bar").QuerySelector("fluent-button"), Is.Not.Null, "The bar cannot be dismissed");
                    Assert.That(TextOf(lastScan.QuerySelector("fluent-badge")!), Is.EqualTo("Completed"));
                    Assert.That(lastScan.QuerySelector(".time")?.TextContent, Is.EqualTo("7 h ago"));
                    Assert.That(TextOf(button), Is.EqualTo("Scan now"));
                    Assert.That(IsDisabled(button), Is.False);
                    Assert.That(notifications.SuccessToasts, Is.Empty);
                    Assert.That(scanNow.Requests, Is.EqualTo(new[] { 4 }));
                    Assert.That(logger.Collector.Count, Is.Zero);
                }
            }
        }

        // An info bar and the failed bar side by side, through two failed sends, the second after the first's bar was
        // dismissed: each bar keeps a key of its own kind, so the page draws both and nothing throws (decisions 4 and 21)
        [Test]
        public void Bars_AnInfoBarThenTwoFailedSends_ShowBothKinds()
        {
            FakeScanNow scanNow = new FakeScanNow();
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), scanNow, new FakeNotificationService(), out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);
                ButtonOf(page, 4)!.Click();
                WaitForButton(page, 4, "Requested");
                clock.Advance(RequestedScans.GiveUpAfter);
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);

                scanNow.Outcome = ScanNowOutcome.NotSent;
                ButtonOf(page, 5)!.Click();
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 2);
                // The failed bar dismissed, so the second failure's bar is a new one the wait can see drawn
                page.Find("fluent-message-bar[intent='error'] fluent-button").Click();
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);
                ButtonOf(page, 3)!.Click();
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 2);

                IReadOnlyList<IElement> bars = page.FindAll("fluent-message-bar").ToList();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                    Assert.That(bars.Select(bar => bar.GetAttribute("intent")), Is.EqualTo(new[] { "error", "info" }));
                    Assert.That(TextOf(bars[0]), Does.Contain("Couldn't send the scan request. The error is in the log."));
                    Assert.That(TextOf(bars[1]), Does.Contain("The scan of ProblemApp hasn't started yet."));
                }
            }
        }

        // A failed bar once dismissed comes back for the next failure, still one bar (decision 21)
        [Test]
        public void FailedBar_WhenDismissedAndASendFailsAgain_ComesBack()
        {
            FakeScanNow scanNow = new FakeScanNow { Outcome = ScanNowOutcome.NotSent };
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), scanNow, new FakeNotificationService(), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);
                ButtonOf(page, 4)!.Click();
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);
                page.Find("fluent-message-bar fluent-button").Click();
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 0);

                ButtonOf(page, 5)!.Click();
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("fluent-message-bar")), Does.Contain("Couldn't send the scan request."));
                    Assert.That(scanNow.Requests, Is.EqualTo(new[] { 4, 5 }));
                }
            }
        }

        // Two rows clicked in quick succession keep their own states, and neither disables another's button (Issue 3 plan,
        // Review Focus 4)
        [Test]
        public void Click_OnTwoRows_KeepsTheirStatesApart()
        {
            FakeScanNow scanNow = new FakeScanNow();
            TaskCompletionSource<ScanNowOutcome> hold = scanNow.Hold(4);
            FakeNotificationService notifications = new FakeNotificationService();
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), scanNow, notifications, out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);

                ButtonOf(page, 4)!.Click();
                WaitForButton(page, 4, "Sending");
                ButtonOf(page, 5)!.Click();
                WaitForButton(page, 5, "Requested");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(ButtonOf(page, 4)!), Is.EqualTo("Sending"));
                    Assert.That(IsDisabled(ButtonOf(page, 4)!), Is.True);
                    Assert.That(IsDisabled(ButtonOf(page, 5)!), Is.True);
                    Assert.That(TextOf(ButtonOf(page, 3)!), Is.EqualTo("Scan now"));
                    Assert.That(IsDisabled(ButtonOf(page, 3)!), Is.False);
                    Assert.That(notifications.SuccessToasts, Is.EqualTo(new[] { "Scan requested for DynamicsWorkbench. Results appear after the next run." }));
                }

                hold.SetResult(ScanNowOutcome.Sent);
                WaitForButton(page, 4, "Requested");
                // The page draws Requested before it asks for the toast, and the held send finished on another thread
                page.WaitForState(() => notifications.SuccessToasts.Count == 2);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(ButtonOf(page, 5)!), Is.EqualTo("Requested"));
                    Assert.That(TextOf(ButtonOf(page, 3)!), Is.EqualTo("Scan now"));
                    Assert.That(notifications.SuccessToasts[1], Is.EqualTo("Scan requested for ProblemApp. Results appear after the next run."));
                    Assert.That(scanNow.Requests, Is.EqualTo(new[] { 4, 5 }));
                }
            }
        }

        // Leaving the page while a send is in flight: the timer stops, nothing is read after, the send is cancelled, and
        // nothing throws or shows (Issue 3 plan, Review Focus 5)
        [Test]
        public async Task Dispose_StopsTheReRead()
        {
            FakeRepositoryListQueries queries = FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive));
            FakeScanNow scanNow = new FakeScanNow();
            TaskCompletionSource<ScanNowOutcome> hold = scanNow.Hold(4);
            FakeNotificationService notifications = new FakeNotificationService();
            using (BunitContext context = PageContext(queries, scanNow, notifications, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);
                Task click = ButtonOf(page, 4)!.ClickAsync(new MouseEventArgs());
                WaitForButton(page, 4, "Sending");
                int readsBefore = queries.ListCalls;

                await context.DisposeComponentsAsync();
                hold.SetResult(ScanNowOutcome.Sent);
                clock.Advance(TimeSpan.FromSeconds(30));
                await click;

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(click.IsCompletedSuccessfully, Is.True);
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                    Assert.That(queries.ListCalls, Is.EqualTo(readsBefore));
                    Assert.That(notifications.SuccessToasts, Is.Empty);
                    Assert.That(scanNow.Requests, Is.EqualTo(new[] { 4 }));
                }
            }
        }

        // Closing the page while its first read runs cancels the read, as it does a re-read (Issue 3 plan, Review Focus 5)
        [Test]
        public async Task Dispose_WhileTheFirstReadRuns_CancelsIt()
        {
            TaskCompletionSource<IReadOnlyList<RepositorySummary>> read = new TaskCompletionSource<IReadOnlyList<RepositorySummary>>();
            FakeRepositoryListQueries queries = new FakeRepositoryListQueries(() => read.Task);
            using (BunitContext context = PageContext(queries, out _, out FakeLogger<Repositories> logger, out _))
            {
                context.Render<Repositories>();

                await context.DisposeComponentsAsync();
                bool cancelled = queries.LastListToken.IsCancellationRequested;
                read.SetCanceled(queries.LastListToken);
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.ListCalls, Is.EqualTo(1));
                    Assert.That(cancelled, Is.True, "The first read was not cancelled when the page closed");
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                    Assert.That(logger.Collector.Count, Is.Zero);
                }
            }
        }

        // Microsoft.Data.SqlClient can report a command the page cancelled as a SqlException rather than a cancellation:
        // the page went away, so the read is not a failed one and nothing is logged (decision 25; Issue 3 plan, Review
        // Focus 5)
        [Test]
        public async Task Dispose_WhileAReReadRunsThatThenThrows_LogsNothing()
        {
            TaskCompletionSource<IReadOnlyList<RepositorySummary>> reRead = new TaskCompletionSource<IReadOnlyList<RepositorySummary>>();
            FakeRepositoryListQueries queries = new FakeRepositoryListQueries(
                () => Task.FromResult(SampleRepositories.Summaries(CompletedAtFive)),
                () => reRead.Task);
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<Repositories> logger, out _))
            {
                IRenderedComponent<Repositories> page = WhenRead(context, 6);
                clock.Advance(Repositories.ReReadInterval);
                page.WaitForState(() => queries.ListCalls == 2);

                await context.DisposeComponentsAsync();
                reRead.SetException(new InvalidOperationException("Operation cancelled by user."));
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastListToken.IsCancellationRequested, Is.True);
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                    Assert.That(logger.Collector.Count, Is.Zero);
                }
            }
        }

        // Fluent's context with the page's services: the queries, a clock at Now that only the test moves, a logger the
        // test can read, and the persisted component state a test can play prerendering with
        private static BunitContext PageContext(FakeRepositoryListQueries queries, out FakeTimeProvider clock, out FakeLogger<Repositories> logger, out BunitPersistentComponentState state)
        {
            return PageContext(queries, new FakeScanNow(), new FakeNotificationService(), out clock, out logger, out state);
        }

        // As above, with the Scan now button's sender and the toasts' service the test holds
        private static BunitContext PageContext(FakeRepositoryListQueries queries, FakeScanNow scanNow, FakeNotificationService notifications, out FakeTimeProvider clock, out FakeLogger<Repositories> logger, out BunitPersistentComponentState state)
        {
            BunitContext context = FluentTestContext.Create();
            clock = new FakeTimeProvider(Now);
            logger = new FakeLogger<Repositories>();
            context.Services.AddSingleton<IRepositoryListQueries>(queries);
            context.Services.AddSingleton<TimeProvider>(clock);
            context.Services.AddSingleton<ILogger<Repositories>>(logger);
            context.Services.AddSingleton<IScanNow>(scanNow);
            // After Fluent's own, so the page gets this one
            context.Services.AddSingleton<INotificationService>(notifications);
            state = context.AddBunitPersistentComponentState();
            FluentTestContext.UseInteractiveServer(context);
            return context;
        }

        // Renders the page and waits until its first read shows this many rows
        private static IRenderedComponent<Repositories> WhenRead(BunitContext context, int rows)
        {
            IRenderedComponent<Repositories> page = context.Render<Repositories>();
            page.WaitForState(() => Rows(page).Count == rows);
            return page;
        }

        // Lets everything already queued on the page's dispatcher run, such as the rest of a read a test has just ended:
        // the dispatcher runs its work in order, so this empty work runs after it
        private static async Task AfterQueuedWorkAsync(BunitContext context)
        {
            await context.Renderer.Dispatcher.InvokeAsync(() => { });
        }

        // Waits on a condition, not an assertion: NUnit counts an assertion that fails inside WaitForAssertion against the
        // test even when a later try passes, so a wait on a send or a timer, which finish on another thread, uses this
        private static void WaitForButton(IRenderedComponent<Repositories> page, int id, string label)
        {
            page.WaitForState(() => ButtonOf(page, id) is IElement button && TextOf(button) == label);
        }

        // The row of the repository with this Id, found by its name's tooltip anchor, or null when it is not shown
        private static IElement? RowOf(IRenderedComponent<Repositories> page, int id)
        {
            return page.FindAll($"#repository-{id}-name").SingleOrDefault()?.Closest("tr");
        }

        // The row's Scan now button, or null when it has none
        private static IElement? ButtonOf(IRenderedComponent<Repositories> page, int id)
        {
            return RowOf(page, id)?.QuerySelectorAll("td")[4].QuerySelector("fluent-button");
        }

        private static bool IsDisabled(IElement button)
        {
            return button.HasAttribute("disabled");
        }

        // Types into the search box as the browser reports it
        private static void Search(IRenderedComponent<Repositories> page, string text)
        {
            page.Find("fluent-text-input").Change(text);
        }

        private static IReadOnlyList<IElement> Rows(IRenderedComponent<Repositories> page)
        {
            return page.FindAll("tbody tr").ToList();
        }

        private static IReadOnlyList<string> Names(IRenderedComponent<Repositories> page)
        {
            return Rows(page).Select(row => row.QuerySelector(".name")!.TextContent).ToList();
        }

        // The Last scan badge of every row
        private static IReadOnlyList<string> Badges(IRenderedComponent<Repositories> page)
        {
            return Rows(page).Select(row => TextOf(row.QuerySelectorAll("td")[2].QuerySelector("fluent-badge")!)).ToList();
        }

        // The text of the tooltip anchored on an element
        private static string TooltipOf(IRenderedComponent<Repositories> page, IElement anchor)
        {
            return TextOf(page.Find($"fluent-tooltip[anchor='{anchor.Id}']"));
        }

        // Text as a person reads it: entities decoded, runs of spaces and line breaks as one space
        private static string TextOf(IRenderedComponent<Repositories> page)
        {
            return Regex.Replace(string.Join(" ", page.Nodes.Select(node => node.TextContent)), @"\s+", " ").Trim();
        }

        private static string TextOf(IElement element)
        {
            return Regex.Replace(element.TextContent, @"\s+", " ").Trim();
        }
    }
}
