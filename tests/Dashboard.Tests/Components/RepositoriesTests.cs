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
using Dashboard.Tests.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The Repositories page without Scan now (#87): its states, each column, the search, and the re-read every 10
    // seconds on a fake clock (Issue 3 design, decisions 1, 2, 9a, 11 to 15, 25, 26, 29 and The page's re-read)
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
                    Assert.That(page.Find(".subtitle").TextContent, Is.EqualTo("Every repository the scanner has seen, its last scan and what is still open."));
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
                        Assert.That(TextOf(cells[4]), Is.Empty);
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

        // Issue 5 adds the row click with Findings; until then no link leads to a dead end (decision 11)
        [Test]
        public void Render_RowsAreNotLinks()
        {
            using (BunitContext context = PageContext(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries(CompletedAtFive)), out _, out _, out _))
            {
                IRenderedComponent<Repositories> page = context.Render<Repositories>();

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(Rows(page), Has.Count.EqualTo(6));
                        Assert.That(page.Find("table").QuerySelectorAll("a"), Is.Empty);
                        Assert.That(page.Markup, Does.Not.Contain("Click a row"));
                    }
                });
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

                slow.SetResult(SampleRepositories.Summaries(CompletedAtFive));
                page.WaitForAssertion(() => Assert.That(Rows(page), Has.Count.EqualTo(6)));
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

        // Fluent's context with the page's services: the queries, a clock at Now that only the test moves, a logger the
        // test can read, and the persisted component state a test can play prerendering with
        private static BunitContext PageContext(FakeRepositoryListQueries queries, out FakeTimeProvider clock, out FakeLogger<Repositories> logger, out BunitPersistentComponentState state)
        {
            BunitContext context = FluentTestContext.Create();
            clock = new FakeTimeProvider(Now);
            logger = new FakeLogger<Repositories>();
            context.Services.AddSingleton<IRepositoryListQueries>(queries);
            context.Services.AddSingleton<TimeProvider>(clock);
            context.Services.AddSingleton<ILogger<Repositories>>(logger);
            state = context.AddBunitPersistentComponentState();
            FluentTestContext.UseInteractiveServer(context);
            return context;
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
