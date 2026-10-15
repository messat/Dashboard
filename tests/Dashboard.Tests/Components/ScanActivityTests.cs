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
    // The Scan activity page (#134): its states, each column, the filters and the URL that holds them, the paging and the
    // re-read every 10 seconds on a fake clock (Issue 4 design, decisions 1 to 7, 10 to 21; Issue 4 plan, Review Focus 1
    // to 4). The page takes its filters from the query string, which bUnit supplies only from the address it navigated
    // to, so each test opens the page at an address, as the nav or a link would.
    [TestFixture]
    public class ScanActivityTests
    {
        // The same "now" as RepositoriesTests, so a run started at 05:00 is 7 h old
        private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 10, 14, 12, 0, 0, TimeSpan.Zero);

        private const string ReadFailedText = "Can't read the scan database right now. The error is in the log. Trying again every 10 seconds.";

        private const string NoScansText = "The nightly job adds a row the first time it runs. Scan now on a repository adds one straight away.";

        [Test]
        public void Render_ShowsTheHeader()
        {
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(SampleScanRuns.PageOf(1, CompletedRun(1, 4))), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Find("h1").TextContent, Is.EqualTo("Scan activity"));
                    Assert.That(page.Find(".subtitle").TextContent, Is.EqualTo("Every scan run, newest first, so you can see the scanner is alive and which runs failed. Click a row to see that repository's findings."));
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
                    Assert.That(page.Find(".status-chips").GetAttribute("role"), Is.EqualTo("group"));
                    Assert.That(page.Find(".status-chips").GetAttribute("aria-label"), Is.EqualTo("Status"));
                    Assert.That(Chips(page).Select(TextOf), Is.EqualTo(new[] { "Running", "Completed", "PartiallyCompleted", "Failed" }));
                    Assert.That(Chips(page).Select(chip => chip.QuerySelector(".dot")?.ClassName), Is.EqualTo(new[] { "dot status-running", "dot status-completed", "dot status-partially-completed", "dot status-failed" }));
                    Assert.That(PressedChips(page), Is.Empty);
                }
            }
        }

        // ScanActivityLoading.dc.html: the header row stays, with six skeleton rows under it, the filters disabled and no
        // data (decision 16)
        [Test]
        public void Render_WhileReading_ShowsTheSkeletonGrid()
        {
            TaskCompletionSource<ScanRunPage> read = new TaskCompletionSource<ScanRunPage>();
            using (BunitContext context = PageContext(new FakeScanRunQueries(() => read.Task), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = Open(context, "/scans");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Find(".count").TextContent, Is.EqualTo("Reading the scan database"));
                    Assert.That(page.FindAll("thead th").Select(TextOf), Is.EqualTo(new[] { "Repository", "Started", "Status", "Duration" }));
                    Assert.That(Rows(page), Has.Count.EqualTo(6));
                    Assert.That(Rows(page), Has.All.Matches<IElement>(row => row.QuerySelectorAll("td").Length == 4
                        && row.QuerySelectorAll("td").All(cell => cell.QuerySelector(".fluent-skeleton") is not null && TextOf(cell).Length == 0)));
                    Assert.That(page.FindAll(".name, fluent-badge"), Is.Empty);
                    Assert.That(page.Find(".grid").GetAttribute("aria-busy"), Is.EqualTo("true"));
                    Assert.That(page.Find("fluent-dropdown").HasAttribute("disabled"), Is.True);
                    Assert.That(Chips(page), Has.All.Matches<IElement>(chip => chip.HasAttribute("disabled")));
                }

                read.SetResult(SampleScanRuns.PageOf(0));
            }
        }

        // ScanActivityEmpty.dc.html, with the filters left enabled (decision 17)
        [Test]
        public void Render_WithNoRuns_ShowsNoScansYet()
        {
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(SampleScanRuns.PageOf(0)), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = Open(context, "/scans");

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(page.Find(".count").TextContent, Is.EqualTo("0 scan runs"));
                        Assert.That(page.Find(".panel h2").TextContent, Is.EqualTo("No scans yet"));
                        Assert.That(TextOf(page.Find(".panel")), Does.Contain(NoScansText));
                        Assert.That(page.FindAll("table"), Is.Empty);
                        Assert.That(page.Find("fluent-dropdown").HasAttribute("disabled"), Is.False);
                        Assert.That(Chips(page), Has.None.Matches<IElement>(chip => chip.HasAttribute("disabled")));
                    }
                });
            }
        }

        // A filtered link opened on a database with no runs at all: the count is the empty state's "0 scan runs", not "0 of 0
        // scan runs", beside the "No scans yet" panel (decisions 12 and 17)
        [Test]
        public void Render_FilteredWithNoRunsAtAll_CountsZeroAndSaysNoScansYet()
        {
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(SampleScanRuns.PageOf(0)), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = Open(context, "/scans?status=Failed");

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(page.Find(".count").TextContent, Is.EqualTo("0 scan runs"));
                        Assert.That(page.Find(".panel h2").TextContent, Is.EqualTo("No scans yet"));
                        Assert.That(TextOf(page.Find(".panel")), Does.Contain(NoScansText));
                        Assert.That(page.FindAll("table"), Is.Empty);
                    }
                });
            }
        }

        // Runs exist but none match: an empty grid would look like a broken read, so the page says so, with a way back
        // (decision 18)
        [Test]
        public void Render_WhenNoneMatch_SaysSoWithClearFilters()
        {
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(new ScanRunPage(Array.Empty<ScanRunRow>(), 0, 14)), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = Open(context, "/scans?status=Failed");

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(page.Find(".panel")), Is.EqualTo("No scan runs match these filters. Clear filters"));
                        Assert.That(page.Find(".panel a").TextContent, Is.EqualTo("Clear filters"));
                        Assert.That(page.Find(".panel a").GetAttribute("href"), Is.EqualTo("/scans"));
                        Assert.That(TextOf(page), Does.Not.Contain("No scans yet"));
                        Assert.That(page.FindAll("table"), Is.Empty);
                        Assert.That(page.Find(".count").TextContent, Is.EqualTo("0 of 14 scan runs"));
                    }
                });
            }
        }

        [Test]
        public void Render_WhenTheReadFails_ShowsTheErrorAndLogsOnce()
        {
            InvalidOperationException failure = new InvalidOperationException("The database went away");
            using (BunitContext context = PageContext(new FakeScanRunQueries(() => throw failure), out _, out FakeLogger<ScanActivity> logger, out _))
            {
                IRenderedComponent<ScanActivity> page = Open(context, "/scans");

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
                        Assert.That(logger.LatestRecord.Message, Is.EqualTo("Could not read the scan database for the Scan activity page"));
                        Assert.That(logger.LatestRecord.Exception, Is.SameAs(failure));
                    }
                });
            }
        }

        // The repository list is part of each read, so its failure is the read's (decision 19)
        [Test]
        public void Render_WhenTheRepositoryListFails_ShowsTheError()
        {
            InvalidOperationException failure = new InvalidOperationException("The database went away");
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(SampleScanRuns.PageOf(1, CompletedRun(1, 4)));
            queries.RepositoriesFailure = failure;
            using (BunitContext context = PageContext(queries, out _, out FakeLogger<ScanActivity> logger, out _))
            {
                IRenderedComponent<ScanActivity> page = Open(context, "/scans");

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(page.Find("fluent-message-bar")), Does.Contain(ReadFailedText));
                        Assert.That(page.FindAll("table"), Is.Empty);
                        Assert.That(queries.ListCalls, Is.Zero);
                        Assert.That(logger.Collector.Count, Is.EqualTo(1));
                        Assert.That(logger.LatestRecord.Message, Is.EqualTo("Could not read the scan database for the Scan activity page"));
                        Assert.That(logger.LatestRecord.Exception, Is.SameAs(failure));
                    }
                });
            }
        }

        // Times come back from SQL Server with DateTimeKind.Unspecified, as these do (decisions 4, 5 and 7)
        [Test]
        public void Render_ShowsEachColumn()
        {
            ScanRunRow run = SampleScanRuns.Run(4, 4, ScanRunStatus.Completed, At(5, 0, 0), At(5, 0, 48));
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(SampleScanRuns.PageOf(1, run)), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 1);

                IElement[] cells = Rows(page).Single().QuerySelectorAll("td").ToArray();
                IElement name = cells[0].QuerySelector(".name")!;
                IElement time = cells[1].QuerySelector(".time")!;
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.FindAll("thead th").Select(TextOf), Is.EqualTo(new[] { "Repository", "Started", "Status", "Duration" }));
                    Assert.That(name.TextContent, Is.EqualTo("ProblemApp"));
                    Assert.That(cells[0].QuerySelector(".project")?.TextContent, Is.EqualTo("Kudos Wall"));
                    Assert.That(TooltipOf(page, name), Is.EqualTo("Azure DevOps ID a10aaa4b-2a48-403e-81dd-8724f07b3f85"));
                    Assert.That(time.TextContent, Is.EqualTo("7 h ago"));
                    Assert.That(TooltipOf(page, time), Is.EqualTo("2026-10-14 05:00 UTC"));
                    Assert.That(TextOf(cells[2].QuerySelector("fluent-badge")!), Is.EqualTo("Completed"));
                    Assert.That(cells[2].QuerySelector("fluent-badge")?.ClassName, Is.EqualTo("status-completed"));
                    Assert.That(TextOf(cells[3]), Is.EqualTo("0:48"));
                }
            }
        }

        // A Running run has the ring in its badge, and a duration only once it has finished: "-" for the eye, "Not
        // finished" for a screen reader (decisions 6 and 7)
        [Test]
        public void Render_ARunningRun_HasTheSpinnerAndNoDuration()
        {
            ScanRunRow run = SampleScanRuns.Run(5, 5, ScanRunStatus.Running, At(11, 29, 0), null);
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(SampleScanRuns.PageOf(1, run)), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 1);

                IElement[] cells = Rows(page).Single().QuerySelectorAll("td").ToArray();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(cells[2].QuerySelector("fluent-badge")!), Is.EqualTo("Running"));
                    Assert.That(cells[2].QuerySelector("fluent-badge fluent-spinner"), Is.Not.Null);
                    Assert.That(cells[1].QuerySelector(".time")?.TextContent, Is.EqualTo("31 min ago"));
                    Assert.That(cells[3].QuerySelector("[aria-hidden='true']")?.TextContent, Is.EqualTo("-"));
                    Assert.That(cells[3].QuerySelector(".visually-hidden")?.TextContent, Is.EqualTo("Not finished"));
                }
            }
        }

        // Criterion 3: a failed run stands out by its red, labelled badge, and the row is never tinted (canvas.json, n-scans)
        [Test]
        public void Render_AFailedRun_HasTheRedLabelledBadge()
        {
            ScanRunRow run = SampleScanRuns.Run(6, 4, ScanRunStatus.Failed, At(5, 0, 0), At(5, 0, 12));
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(SampleScanRuns.PageOf(1, run)), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 1);

                IElement row = Rows(page).Single();
                IElement badge = row.QuerySelectorAll("td")[2].QuerySelector("fluent-badge")!;
                IReadOnlyList<IElement> rowAndCells = new[] { row }.Concat(row.QuerySelectorAll("td")).ToList();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(badge), Is.EqualTo("Failed"));
                    Assert.That(badge.ClassName, Is.EqualTo("status-failed"));
                    Assert.That(badge.QuerySelector("fluent-spinner"), Is.Null);
                    Assert.That(rowAndCells, Has.None.Matches<IElement>(element => (element.ClassName ?? string.Empty).Contains("status-", StringComparison.Ordinal)));
                    Assert.That(rowAndCells, Has.None.Matches<IElement>(element => Regex.IsMatch(element.GetAttribute("style") ?? string.Empty, "color|background", RegexOptions.IgnoreCase)));
                    Assert.That(TextOf(row.QuerySelectorAll("td")[3]), Is.EqualTo("0:12"));
                }
            }
        }

        // The project alone cannot tell the two victim-repo rows in Kudos Wall apart, so their ids' first 8 characters
        // follow it (decision 4)
        [Test]
        public void Render_TwinRepositories_ShowTheIdsStart()
        {
            ScanRunPage runs = SampleScanRuns.PageOf(3, CompletedRun(13, 1), CompletedRun(12, 6), CompletedRun(11, 4));
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(runs), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 3);

                IReadOnlyDictionary<string, string> projectLines = ProjectLines(page);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(projectLines["Azure DevOps ID 36c582af-93e3-1074-ddb1-59e2d924a496"], Is.EqualTo("Kudos Wall · 36c582af"));
                    Assert.That(projectLines["Azure DevOps ID a94e21f6-edd0-4fa7-be1e-100495de6249"], Is.EqualTo("Kudos Wall · a94e21f6"));
                    Assert.That(projectLines["Azure DevOps ID a10aaa4b-2a48-403e-81dd-8724f07b3f85"], Is.EqualTo("Kudos Wall"));
                }
            }
        }

        // The twins come from the repository list, not from the page of runs, so the rule holds when the other twin has no
        // run here (decision 4)
        [Test]
        public void Render_ATwinWhoseOtherHasNoRunHere_StillShowsTheIdsStart()
        {
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(SampleScanRuns.PageOf(1, CompletedRun(13, 1))), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 1);

                Assert.That(ProjectLines(page)["Azure DevOps ID a94e21f6-edd0-4fa7-be1e-100495de6249"], Is.EqualTo("Kudos Wall · a94e21f6"));
            }
        }

        // Findings exists now, so the row opens its repository's findings: the name is a link there, as the subtitle says,
        // and is the only link in a row (Issue 5 design, decision 48; Issue 4 design, decision 15)
        [Test]
        public void Render_NamesLinkToTheirFindings()
        {
            ScanRunPage runs = SampleScanRuns.PageOf(3, CompletedRun(13, 1), CompletedRun(12, 6), CompletedRun(11, 4));
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(runs), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 3);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.Find(".subtitle").TextContent, Is.EqualTo("Every scan run, newest first, so you can see the scanner is alive and which runs failed. Click a row to see that repository's findings."));
                    Assert.That(Rows(page).Select(row => (row.QuerySelector(".name")!.TextContent, row.QuerySelector(".name")!.TagName, row.QuerySelector(".name")!.GetAttribute("href"))), Is.EqualTo(new[]
                    {
                        ("victim-repo", "A", "/findings?repo=1"),
                        ("victim-repo", "A", "/findings?repo=6"),
                        ("ProblemApp", "A", "/findings?repo=4")
                    }));
                    Assert.That(page.Find("table").QuerySelectorAll("a"), Has.Count.EqualTo(3));
                }
            }
        }

        // A click anywhere on a row opens its repository's findings, filtered to it (decision 48)
        [Test]
        public void RowClick_OpensTheRepositorysFindings()
        {
            ScanRunPage runs = SampleScanRuns.PageOf(2, CompletedRun(12, 6), CompletedRun(11, 4));
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(runs), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 2);

                Rows(page)[1].Click();

                Assert.That(context.Services.GetRequiredService<NavigationManager>().Uri, Is.EqualTo("http://localhost/findings?repo=4"));
            }
        }

        // The name's link leaves the row's click to the browser: a click on it must not also run the row's, which would open
        // the findings in this tab as well as in the new one a Ctrl-click opens (decision 48)
        [Test]
        public void Name_Click_DoesNotAlsoRunTheRowsClick()
        {
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(SampleScanRuns.PageOf(1, CompletedRun(11, 4))), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 1);
                string before = context.Services.GetRequiredService<NavigationManager>().Uri;

                page.Find("#scan-run-11-name").Click();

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
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(SampleScanRuns.PageOf(1, CompletedRun(11, 4))), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 1);
                BunitNavigationManager navigation = context.Services.GetRequiredService<BunitNavigationManager>();
                int navigations = navigation.History.Count;

                page.Find("#scan-run-11-name").KeyDown(new KeyboardEventArgs { Key = "Enter", Code = code });
                // The browser clicks a focused link when Enter goes down on it, and follows it itself
                page.Find("#scan-run-11-name").Click();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(navigation.History, Has.Count.EqualTo(navigations), "The row's click added a navigation");
                    Assert.That(page.Find("#scan-run-11-name").GetAttribute("href"), Is.EqualTo("/findings?repo=4"));
                    Assert.That(FindingsTests.LinkDefaultsPrevented(page.Find("#scan-run-11-name")), Is.Empty);
                }
            }
        }

        // Beside the filters, the noun following the total; with a filter on, the matching runs of the total (decision 12)
        [TestCase("/scans", 1, 1, "1 scan run")]
        [TestCase("/scans", 14, 14, "14 scan runs")]
        [TestCase("/scans?status=Failed", 3, 14, "3 of 14 scan runs")]
        public void Render_Counts(string address, int matching, int total, string expected)
        {
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(new ScanRunPage(Runs(matching), matching, total)), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, address, matching);

                Assert.That(page.Find(".count").TextContent, Is.EqualTo(expected));
            }
        }

        // A shared link opens on its filters: the repository by its Repositories.Id and each status by name, sent to the
        // query with the statuses in the enum's order (decision 11)
        [Test]
        public void Open_WithAQuery_ReadsWithItsFilter()
        {
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(SampleScanRuns.PageOf(14, CompletedRun(1, 3)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans?repo=3&status=Failed&status=Running", 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastFilter?.RepositoryId, Is.EqualTo(3));
                    Assert.That(queries.LastFilter?.Statuses, Is.EqualTo(new[] { ScanRunStatus.Running, ScanRunStatus.Failed }));
                    Assert.That(SelectedOption(page), Is.EqualTo("Kudos-Wall · Kudos Wall"));
                    Assert.That(PressedChips(page), Is.EqualTo(new[] { "Running", "Failed" }));
                    Assert.That(queries.ListCalls, Is.EqualTo(1));
                }
            }
        }

        // A hand-edited or stale URL: repo is not a number and is read as a string, so Blazor does not throw; "1" is not a
        // status name, though Enum.TryParse would take it for Completed; names are read ignoring case; and an unknown name is
        // left out (Issue 4 plan, Review Focus 1)
        [Test]
        public void Open_WithAMalformedQuery_KeepsWhatItCanRead()
        {
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(SampleScanRuns.PageOf(14, CompletedRun(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans?repo=abc&status=1&status=failed&status=Nope", 1);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                    Assert.That(queries.LastFilter?.RepositoryId, Is.Null);
                    Assert.That(queries.LastFilter?.Statuses, Is.EqualTo(new[] { ScanRunStatus.Failed }));
                    Assert.That(SelectedOption(page), Is.EqualTo("All repositories"));
                    Assert.That(PressedChips(page), Is.EqualTo(new[] { "Failed" }));
                }
            }
        }

        // A repository Id the scan database does not have is ignored, so every run is read (decision 11)
        [Test]
        public void Open_WithAnUnknownRepository_ReadsAll()
        {
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(new ScanRunPage(Runs(14), 14, 14));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans?repo=99", 14);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastFilter?.RepositoryId, Is.Null);
                    Assert.That(queries.LastFilter?.Statuses, Is.Empty);
                    Assert.That(SelectedOption(page), Is.EqualTo("All repositories"));
                    Assert.That(page.Find(".count").TextContent, Is.EqualTo("14 scan runs"));
                }
            }
        }

        // A link to a repository that has no runs, such as one from Home for a repository only ever scanned locally: the
        // select shows it, and the page says nothing matches rather than that there are no scans (Issue 4 plan, Review
        // Focus 4)
        [Test]
        public void Open_WithARepositoryThatHasNoRuns_SaysNoneMatch()
        {
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(new ScanRunPage(Array.Empty<ScanRunRow>(), 0, 14));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = Open(context, "/scans?repo=2");

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(queries.LastFilter?.RepositoryId, Is.EqualTo(2));
                        Assert.That(SelectedOption(page), Is.EqualTo("Power Platform ALM · Kudos Wall"));
                        Assert.That(TextOf(page.Find(".panel")), Does.Contain("No scan runs match these filters."));
                        Assert.That(TextOf(page), Does.Not.Contain("No scans yet"));
                        Assert.That(page.Find(".count").TextContent, Is.EqualTo("0 of 14 scan runs"));
                    }
                });
            }
        }

        // A repository chosen: read at once, and written to the URL in place of the last entry, so Back leaves the page.
        // The URL coming back to the page is its own filter, so it is not read twice (decision 11).
        [Test]
        public async Task Select_ARepository_ReadsAndWritesTheUrl()
        {
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(SampleScanRuns.PageOf(14, CompletedRun(1, 6)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 1);

                Choose(page, "victim-repo · Kudos Wall · 36c582af");
                page.WaitForState(() => queries.ListCalls == 2);
                await AfterQueuedWorkAsync(context);

                NavigationHistory written = LastNavigation(context);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastFilter?.RepositoryId, Is.EqualTo(6));
                    Assert.That(queries.LastFilter?.Statuses, Is.Empty);
                    Assert.That(PathAndQuery(written), Is.EqualTo("/scans?repo=6"));
                    Assert.That(written.Options.ReplaceHistoryEntry, Is.True);
                    Assert.That(SelectedOption(page), Is.EqualTo("victim-repo · Kudos Wall · 36c582af"));
                    Assert.That(page.Find(".count").TextContent, Is.EqualTo("1 of 14 scan runs"));
                    Assert.That(queries.ListCalls, Is.EqualTo(2));
                }
            }
        }

        // Each chip pressed reads and writes the URL, the statuses in the enum's order whichever was pressed first
        // (decisions 10 and 11)
        [Test]
        public async Task Chip_Pressed_ReadsAndWritesTheUrl()
        {
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(SampleScanRuns.PageOf(14, CompletedRun(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 1);

                Press(page, "Failed");
                page.WaitForState(() => queries.ListCalls == 2);
                await AfterQueuedWorkAsync(context);
                NavigationHistory first = LastNavigation(context);
                IReadOnlyList<ScanRunStatus>? firstStatuses = queries.LastFilter?.Statuses;

                Press(page, "Running");
                page.WaitForState(() => queries.ListCalls == 3);
                await AfterQueuedWorkAsync(context);
                NavigationHistory second = LastNavigation(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(firstStatuses, Is.EqualTo(new[] { ScanRunStatus.Failed }));
                    Assert.That(PathAndQuery(first), Is.EqualTo("/scans?status=Failed"));
                    Assert.That(first.Options.ReplaceHistoryEntry, Is.True);
                    Assert.That(queries.LastFilter?.Statuses, Is.EqualTo(new[] { ScanRunStatus.Running, ScanRunStatus.Failed }));
                    Assert.That(queries.LastFilter?.RepositoryId, Is.Null);
                    Assert.That(PathAndQuery(second), Is.EqualTo("/scans?status=Running&status=Failed"));
                    Assert.That(second.Options.ReplaceHistoryEntry, Is.True);
                    Assert.That(PressedChips(page), Is.EqualTo(new[] { "Running", "Failed" }));
                    Assert.That(queries.ListCalls, Is.EqualTo(3));
                }
            }
        }

        [Test]
        public async Task Chip_PressedAgain_Unpresses()
        {
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(SampleScanRuns.PageOf(14, CompletedRun(1, 4)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 1);
                Press(page, "Failed");
                page.WaitForState(() => queries.ListCalls == 2);

                Press(page, "Failed");
                page.WaitForState(() => queries.ListCalls == 3);
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastFilter?.Statuses, Is.Empty);
                    Assert.That(PressedChips(page), Is.Empty);
                    Assert.That(PathAndQuery(LastNavigation(context)), Is.EqualTo("/scans"));
                    Assert.That(page.Find(".count").TextContent, Is.EqualTo("14 scan runs"));
                }
            }
        }

        // Chips clicked faster than the page's own address updates come back. A real circuit hands each echo back after the
        // clicks already sent, in the order written, so here Running and Failed are clicked, the first echo comes back,
        // Completed is clicked, and then the other two echoes come back. The first echo, ?status=Running, once looked like a
        // new filter: the page took it and unpressed Failed, and Completed then wrote Running and Completed, losing Failed.
        // Each echo is now known as the page's own write and ignored, so all three stand, no echo is read, and the address
        // ends as the last one written (Issue 4a design, decisions 9 and 11). bUnit's own navigation manager answers at
        // once, so the echoes are held back by one the test registers, which the page and its query values both take.
        [Test]
        public async Task Chips_ClickedFasterThanTheirEchoes_AllStand()
        {
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(SampleScanRuns.PageOf(14, CompletedRun(1, 4)));
            HeldNavigationManager navigation = new HeldNavigationManager();
            using (BunitContext context = HeldPageContext(queries, navigation))
            {
                // The navigation manager starts at /scans, so the page opens there with nothing held
                IRenderedComponent<ScanActivity> page = context.Render<ScanActivity>();
                page.WaitForState(() => Rows(page).Count == 1 && page.FindAll(".fluent-skeleton").Count == 0);

                Press(page, "Running");
                page.WaitForState(() => queries.ListCalls == 2);
                Press(page, "Failed");
                page.WaitForState(() => queries.ListCalls == 3);
                await context.Renderer.Dispatcher.InvokeAsync(navigation.ReleaseNext);
                int readsBeforeCompleted = queries.ListCalls;
                Press(page, "Completed");
                page.WaitForState(() => queries.ListCalls == readsBeforeCompleted + 1);
                await context.Renderer.Dispatcher.InvokeAsync(navigation.ReleaseNext);
                await context.Renderer.Dispatcher.InvokeAsync(navigation.ReleaseNext);
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(PressedChips(page), Is.EqualTo(new[] { "Running", "Completed", "Failed" }));
                    Assert.That(queries.LastFilter?.RepositoryId, Is.Null);
                    Assert.That(queries.LastFilter?.Statuses, Is.EqualTo(new[] { ScanRunStatus.Running, ScanRunStatus.Completed, ScanRunStatus.Failed }));
                    Assert.That(new Uri(navigation.Uri).PathAndQuery, Is.EqualTo("/scans?status=Running&status=Completed&status=Failed"));
                    Assert.That(navigation.Held, Is.Empty);
                    // The first read and one for each click: no echo is read
                    Assert.That(queries.ListCalls, Is.EqualTo(4));
                }
            }
        }

        // A link used while the page's own address updates are still on their way. The circuit hands the server
        // navigations in the order the browser applied them, so the link arrives first and the browser applied the
        // page's two writes after it, ending at ?status=Running&status=Failed. The link is no echo, so the page takes its
        // filters and forgets the writes on their way, and then takes each as it arrives, as it would a link, ending where
        // the browser is rather than showing the link's filters under another address (Issue 4a design, decision 9).
        [Test]
        public async Task Chips_ALinkArrivingBeforeTheirEchoes_EndsWhereTheBrowserIs()
        {
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(SampleScanRuns.PageOf(14, CompletedRun(1, 4)));
            HeldNavigationManager navigation = new HeldNavigationManager();
            using (BunitContext context = HeldPageContext(queries, navigation))
            {
                IRenderedComponent<ScanActivity> page = context.Render<ScanActivity>();
                page.WaitForState(() => Rows(page).Count == 1 && page.FindAll(".fluent-skeleton").Count == 0);

                Press(page, "Running");
                page.WaitForState(() => queries.ListCalls == 2);
                Press(page, "Failed");
                page.WaitForState(() => queries.ListCalls == 3);
                await context.Renderer.Dispatcher.InvokeAsync(() => navigation.FollowLink("/scans?repo=2"));
                await context.Renderer.Dispatcher.InvokeAsync(navigation.ReleaseNext);
                await context.Renderer.Dispatcher.InvokeAsync(navigation.ReleaseNext);
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(new Uri(navigation.Uri).PathAndQuery, Is.EqualTo("/scans?status=Running&status=Failed"));
                    Assert.That(navigation.Held, Is.Empty);
                    Assert.That(queries.LastFilter?.RepositoryId, Is.Null);
                    Assert.That(queries.LastFilter?.Statuses, Is.EqualTo(new[] { ScanRunStatus.Running, ScanRunStatus.Failed }));
                    Assert.That(PressedChips(page), Is.EqualTo(new[] { "Running", "Failed" }));
                    Assert.That(SelectedOption(page), Is.EqualTo("All repositories"));
                }
            }
        }

        // A filter changed on page 2 goes back to page 1, since the old page number means nothing for the new runs
        // (decision 11)
        [Test]
        public void Filter_Changed_GoesBackToTheFirstPage()
        {
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(new ScanRunPage(Runs(50), 120, 120));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 50);
                NextPage(page);
                page.WaitForState(() => queries.ListCalls == 2 && PaginatorText(page) == "Page 2 of 3");

                Press(page, "Failed");
                page.WaitForState(() => queries.ListCalls == 3 && PaginatorText(page) == "Page 1 of 3");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastSkip, Is.Zero);
                    Assert.That(queries.LastTake, Is.EqualTo(ScanActivity.PageSize));
                    Assert.That(queries.LastFilter?.Statuses, Is.EqualTo(new[] { ScanRunStatus.Failed }));
                }
            }
        }

        // The nav item clicked while filtered: the same page gets a URL with no query, clears its filters and reads again
        // (Issue 4 plan, Review Focus 2)
        [Test]
        public void Navigate_ToTheBarePage_ClearsTheFiltersAndReads()
        {
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(SampleScanRuns.PageOf(14, CompletedRun(1, 3)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans?repo=3&status=Failed", 1);

                context.Services.GetRequiredService<NavigationManager>().NavigateTo("/scans");
                page.WaitForState(() => queries.ListCalls == 2 && PressedChips(page).Count == 0);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.LastFilter?.RepositoryId, Is.Null);
                    Assert.That(queries.LastFilter?.Statuses, Is.Empty);
                    Assert.That(queries.LastSkip, Is.Zero);
                    Assert.That(SelectedOption(page), Is.EqualTo("All repositories"));
                    Assert.That(page.Find(".count").TextContent, Is.EqualTo("14 scan runs"));
                }
            }
        }

        // A filter changed while the last change's read still runs: that older read answers last, and its rows, for a
        // filter no longer chosen, are dropped (Issue 4 plan, Review Focus 3)
        [Test]
        public async Task Filter_ChangedWhileAReadRuns_ShowsOnlyTheNewFiltersRows()
        {
            TaskCompletionSource<ScanRunPage> failedOnly = new TaskCompletionSource<ScanRunPage>(TaskCreationOptions.RunContinuationsAsynchronously);
            ScanRunRow running = SampleScanRuns.Run(31, 5, ScanRunStatus.Running, At(11, 59, 0), null);
            FakeScanRunQueries queries = new FakeScanRunQueries(
                () => Task.FromResult(new ScanRunPage(Runs(3), 3, 3)),
                () => failedOnly.Task,
                () => Task.FromResult(new ScanRunPage(new[] { running }, 1, 3)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 3);

                Press(page, "Failed");
                page.WaitForState(() => queries.ListCalls == 2);
                Press(page, "Running");
                page.WaitForState(() => Rows(page).Count == 1);

                ScanRunRow failed = SampleScanRuns.Run(21, 4, ScanRunStatus.Failed, At(5, 0, 0), At(5, 0, 12));
                failedOnly.SetResult(new ScanRunPage(new[] { failed }, 1, 3));
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Names(page), Is.EqualTo(new[] { "DynamicsWorkbench" }));
                    Assert.That(Badges(page), Is.EqualTo(new[] { "Running" }));
                    Assert.That(page.Find(".count").TextContent, Is.EqualTo("1 of 3 scan runs"));
                    Assert.That(queries.LastFilter?.Statuses, Is.EqualTo(new[] { ScanRunStatus.Running, ScanRunStatus.Failed }));
                }
            }
        }

        // An older read that fails once a newer one has read says nothing of the database: no bar and no log line (Issue 4
        // plan, Review Focus 3; decision 19)
        [Test]
        public async Task Filter_ChangedWhileAReadRunsThatThenFails_ShowsNoError()
        {
            TaskCompletionSource<ScanRunPage> failedOnly = new TaskCompletionSource<ScanRunPage>(TaskCreationOptions.RunContinuationsAsynchronously);
            ScanRunRow running = SampleScanRuns.Run(31, 5, ScanRunStatus.Running, At(11, 59, 0), null);
            FakeScanRunQueries queries = new FakeScanRunQueries(
                () => Task.FromResult(new ScanRunPage(Runs(3), 3, 3)),
                () => failedOnly.Task,
                () => Task.FromResult(new ScanRunPage(new[] { running }, 1, 3)));
            using (BunitContext context = PageContext(queries, out _, out FakeLogger<ScanActivity> logger, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 3);

                Press(page, "Failed");
                page.WaitForState(() => queries.ListCalls == 2);
                Press(page, "Running");
                page.WaitForState(() => Rows(page).Count == 1);

                failedOnly.SetException(new InvalidOperationException("The database went away"));
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.FindAll("fluent-message-bar"), Is.Empty);
                    Assert.That(logger.Collector.Count, Is.Zero);
                    Assert.That(Names(page), Is.EqualTo(new[] { "DynamicsWorkbench" }));
                }
            }
        }

        // The same for a re-read: one that answers after a filter change is for the old filter, and is dropped (Issue 4
        // plan, Review Focus 3)
        [Test]
        public async Task ReRead_ThatAnswersAfterAFilterChange_IsDropped()
        {
            TaskCompletionSource<ScanRunPage> reRead = new TaskCompletionSource<ScanRunPage>(TaskCreationOptions.RunContinuationsAsynchronously);
            ScanRunRow running = SampleScanRuns.Run(31, 5, ScanRunStatus.Running, At(11, 59, 0), null);
            FakeScanRunQueries queries = new FakeScanRunQueries(
                () => Task.FromResult(new ScanRunPage(Runs(3), 3, 3)),
                () => reRead.Task,
                () => Task.FromResult(new ScanRunPage(new[] { running }, 1, 3)));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 3);
                clock.Advance(ScanActivity.ReReadInterval);
                page.WaitForState(() => queries.ListCalls == 2);

                Press(page, "Running");
                page.WaitForState(() => Rows(page).Count == 1);
                reRead.SetResult(new ScanRunPage(Runs(3), 3, 3));
                await AfterQueuedWorkAsync(context);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Names(page), Is.EqualTo(new[] { "DynamicsWorkbench" }));
                    Assert.That(page.Find(".count").TextContent, Is.EqualTo("1 of 3 scan runs"));
                }
            }
        }

        // Fluent's paginator under the grid only when more than one page of runs matches (decision 13)
        [Test]
        public void Render_FiftyMatching_HasNoPaginator()
        {
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(new ScanRunPage(Runs(50), 50, 50)), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 50);

                Assert.That(page.FindAll(".fluent-paginator"), Is.Empty);
            }
        }

        [Test]
        public void Render_FiftyOneMatching_HasAPaginator()
        {
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(new ScanRunPage(Runs(50), 51, 51)), out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 50);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(page.FindAll(".fluent-paginator"), Has.Count.EqualTo(1));
                    Assert.That(PaginatorText(page), Is.EqualTo("Page 1 of 2"));
                }
            }
        }

        // Each page is read on its own, 50 runs at a time, in SQL (decision 13)
        [Test]
        public void Page_Two_AsksForTheNextFifty()
        {
            ScanRunRow oldest = SampleScanRuns.Run(1, 2, ScanRunStatus.Completed, At(1, 0, 0), At(1, 0, 30));
            FakeScanRunQueries queries = new FakeScanRunQueries(
                () => Task.FromResult(new ScanRunPage(Runs(50), 51, 51)),
                () => Task.FromResult(new ScanRunPage(new[] { oldest }, 51, 51)));
            using (BunitContext context = PageContext(queries, out _, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 50);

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

        // A Running run should turn Completed without a reload: the page reads again every 10 seconds, the same filter and
        // the same page (decision 14)
        [Test]
        public void ReRead_AfterTenSeconds_ReadsAgainWithTheSameFilterAndPage()
        {
            ScanRunRow running = SampleScanRuns.Run(1, 4, ScanRunStatus.Running, At(11, 59, 0), null);
            FakeScanRunQueries queries = new FakeScanRunQueries(
                () => Task.FromResult(new ScanRunPage(Runs(50), 51, 51)),
                () => Task.FromResult(new ScanRunPage(new[] { running }, 51, 51)),
                () => Task.FromResult(new ScanRunPage(new[] { running with { Status = ScanRunStatus.Completed, CompletedUtc = At(11, 59, 30) } }, 51, 51)));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans?repo=4&status=Running&status=Completed", 50);
                NextPage(page);
                page.WaitForState(() => Rows(page).Count == 1 && Badges(page).Single() == "Running");

                clock.Advance(TimeSpan.FromSeconds(9));
                Assert.That(queries.ListCalls, Is.EqualTo(2));
                clock.Advance(TimeSpan.FromSeconds(1));
                page.WaitForState(() => Badges(page).SingleOrDefault() == "Completed");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(queries.ListCalls, Is.EqualTo(3));
                    Assert.That(queries.LastFilter?.RepositoryId, Is.EqualTo(4));
                    Assert.That(queries.LastFilter?.Statuses, Is.EqualTo(new[] { ScanRunStatus.Running, ScanRunStatus.Completed }));
                    Assert.That(queries.LastSkip, Is.EqualTo(50));
                    Assert.That(queries.LastTake, Is.EqualTo(50));
                    Assert.That(TextOf(Rows(page).Single().QuerySelectorAll("td")[3]), Is.EqualTo("0:30"));
                    Assert.That(PaginatorText(page), Is.EqualTo("Page 2 of 2"));
                }
            }
        }

        // A tick that comes while the last read is still running is skipped, not queued (decision 14)
        [Test]
        public void ReRead_WhileTheLastIsStillReading_IsSkipped()
        {
            TaskCompletionSource<ScanRunPage> slow = new TaskCompletionSource<ScanRunPage>(TaskCreationOptions.RunContinuationsAsynchronously);
            ScanRunPage runs = new ScanRunPage(Runs(3), 3, 3);
            FakeScanRunQueries queries = new FakeScanRunQueries(
                () => Task.FromResult(runs),
                () => slow.Task,
                () => Task.FromResult(runs));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 3);

                clock.Advance(ScanActivity.ReReadInterval);
                page.WaitForState(() => queries.ListCalls == 2);
                clock.Advance(ScanActivity.ReReadInterval);
                clock.Advance(ScanActivity.ReReadInterval);
                Assert.That(queries.ListCalls, Is.EqualTo(2));

                // The slow read answers with four runs, not the three already drawn, so waiting for four really waits for the
                // slow read to be drawn (Issue 4a design, decision 7)
                slow.SetResult(new ScanRunPage(Runs(4), 4, 4));
                page.WaitForState(() => Rows(page).Count == 4);
                Assert.That(queries.ListCalls, Is.EqualTo(2), "The ticks during the slow read were queued");

                clock.Advance(ScanActivity.ReReadInterval);
                page.WaitForState(() => queries.ListCalls == 3);
            }
        }

        // Stale rows with a clear warning beat a blank page, and one outage is one Error line (decision 19)
        [Test]
        public void ReRead_WhenItFails_KeepsTheRowsShowsTheBarAndLogsOnce()
        {
            FakeScanRunQueries queries = new FakeScanRunQueries(
                () => Task.FromResult(new ScanRunPage(Runs(3), 3, 3)),
                () => throw new InvalidOperationException("The database went away"));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<ScanActivity> logger, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 3);

                clock.Advance(ScanActivity.ReReadInterval);
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);
                clock.Advance(ScanActivity.ReReadInterval);
                page.WaitForState(() => queries.ListCalls == 3);

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(page.Find("fluent-message-bar")), Does.Contain(ReadFailedText));
                        Assert.That(Rows(page), Has.Count.EqualTo(3));
                        Assert.That(page.Find(".count").TextContent, Is.EqualTo("3 scan runs"));
                        Assert.That(logger.Collector.Count, Is.EqualTo(1));
                        Assert.That(logger.LatestRecord.Level, Is.EqualTo(LogLevel.Error));
                        Assert.That(logger.LatestRecord.Message, Is.EqualTo("Could not read the scan database for the Scan activity page"));
                    }
                });
            }
        }

        [Test]
        public void ReRead_WhenItReadsAgain_RemovesTheBarAndLogsOnce()
        {
            FakeScanRunQueries queries = new FakeScanRunQueries(
                () => Task.FromResult(new ScanRunPage(Runs(3), 3, 3)),
                () => throw new InvalidOperationException("The database went away"),
                () => Task.FromResult(new ScanRunPage(Runs(3), 3, 3)));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<ScanActivity> logger, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 3);
                clock.Advance(ScanActivity.ReReadInterval);
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 1);

                clock.Advance(ScanActivity.ReReadInterval);
                page.WaitForState(() => page.FindAll("fluent-message-bar").Count == 0);
                clock.Advance(ScanActivity.ReReadInterval);
                page.WaitForState(() => queries.ListCalls == 4);

                page.WaitForAssertion(() =>
                {
                    IReadOnlyList<FakeLogRecord> records = logger.Collector.GetSnapshot();
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(records.Select(record => record.Level), Is.EqualTo(new[] { LogLevel.Error, LogLevel.Information }));
                        Assert.That(records[1].Message, Is.EqualTo("The Scan activity page can read the scan database again"));
                        Assert.That(Rows(page), Has.Count.EqualTo(3));
                    }
                });
            }
        }

        // Prerendering read and persisted the page and the repository list; the interactive render uses them, so a page
        // view reads once (decision 14)
        [Test]
        public void Render_AfterPrerendering_UsesThePersistedPage()
        {
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(SampleScanRuns.PageOf(0));
            using (BunitContext context = PageContext(queries, out _, out _, out BunitPersistentComponentState state))
            {
                state.Persist(ScanActivity.PersistedStateKey, new ScanActivity.PersistedState(new ScanRunPage(Runs(14), 14, 14), SampleScanRuns.Options(), ReadFailed: false));

                IRenderedComponent<ScanActivity> page = Open(context, "/scans");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Rows(page), Has.Count.EqualTo(14));
                    Assert.That(page.Find(".count").TextContent, Is.EqualTo("14 scan runs"));
                    Assert.That(Options(page), Has.Count.EqualTo(7));
                    Assert.That(queries.ListCalls, Is.Zero);
                }
            }
        }

        // The page restored from prerendering works its twins out from the restored repository list, as a read does
        // (decision 4)
        [Test]
        public void Render_AfterPrerendering_ShowsTheTwinsProjectLines()
        {
            ScanRunPage runs = SampleScanRuns.PageOf(2, CompletedRun(13, 1), CompletedRun(12, 6));
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(SampleScanRuns.PageOf(0));
            using (BunitContext context = PageContext(queries, out _, out _, out BunitPersistentComponentState state))
            {
                state.Persist(ScanActivity.PersistedStateKey, new ScanActivity.PersistedState(runs, SampleScanRuns.Options(), ReadFailed: false));

                IRenderedComponent<ScanActivity> page = Open(context, "/scans");

                IReadOnlyDictionary<string, string> projectLines = ProjectLines(page);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(projectLines["Azure DevOps ID 36c582af-93e3-1074-ddb1-59e2d924a496"], Is.EqualTo("Kudos Wall · 36c582af"));
                    Assert.That(projectLines["Azure DevOps ID a94e21f6-edd0-4fa7-be1e-100495de6249"], Is.EqualTo("Kudos Wall · a94e21f6"));
                    Assert.That(queries.ListCalls, Is.Zero);
                }
            }
        }

        // A failure found while prerendering is shown and already logged; the timer tries again (decision 19)
        [Test]
        public void Render_AfterAFailedPrerender_ShowsTheErrorWithoutReadingOrLogging()
        {
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(new ScanRunPage(Runs(3), 3, 3));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<ScanActivity> logger, out BunitPersistentComponentState state))
            {
                state.Persist(ScanActivity.PersistedStateKey, new ScanActivity.PersistedState(Page: null, Repositories: null, ReadFailed: true));

                IRenderedComponent<ScanActivity> page = Open(context, "/scans");

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(page.Find("fluent-message-bar")), Does.Contain(ReadFailedText));
                    Assert.That(queries.ListCalls, Is.Zero);
                    Assert.That(logger.Collector.Count, Is.Zero);
                }

                clock.Advance(ScanActivity.ReReadInterval);

                page.WaitForState(() => Rows(page).Count == 3);
                Assert.That(logger.LatestRecord.Message, Is.EqualTo("The Scan activity page can read the scan database again"));
            }
        }

        [Test]
        public void Render_WhenPersistingSavesThePage()
        {
            ScanRunPage runs = new ScanRunPage(Runs(3), 3, 14);
            using (BunitContext context = PageContext(FakeScanRunQueries.Returning(runs), out _, out _, out BunitPersistentComponentState state))
            {
                WhenRead(context, "/scans", 3);

                state.TriggerOnPersisting();

                bool found = state.TryTake(ScanActivity.PersistedStateKey, out ScanActivity.PersistedState? saved);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(found, Is.True);
                    Assert.That(saved?.Page?.Rows, Is.EqualTo(runs.Rows));
                    Assert.That(saved?.Page?.MatchingCount, Is.EqualTo(3));
                    Assert.That(saved?.Page?.TotalCount, Is.EqualTo(14));
                    Assert.That(saved?.Repositories, Is.EqualTo(SampleScanRuns.Options()));
                    Assert.That(saved?.ReadFailed, Is.False);
                }
            }
        }

        // Leaving the page: the timer stops, nothing is read after, and nothing throws (decision 14)
        [Test]
        public async Task Dispose_StopsTheReRead()
        {
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(new ScanRunPage(Runs(3), 3, 3));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out _, out _))
            {
                WhenRead(context, "/scans", 3);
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

        // Microsoft.Data.SqlClient can report a command the page cancelled as a SqlException rather than a cancellation:
        // the page went away, so the read is not a failed one and nothing is logged (decision 19)
        [Test]
        public async Task Dispose_WhileAReadRunsThatThenThrows_LogsNothing()
        {
            TaskCompletionSource<ScanRunPage> reRead = new TaskCompletionSource<ScanRunPage>();
            FakeScanRunQueries queries = new FakeScanRunQueries(
                () => Task.FromResult(new ScanRunPage(Runs(3), 3, 3)),
                () => reRead.Task);
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<ScanActivity> logger, out _))
            {
                IRenderedComponent<ScanActivity> page = WhenRead(context, "/scans", 3);
                clock.Advance(ScanActivity.ReReadInterval);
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

        // Fluent's context with the page's services: the queries, a clock at Now that only the test moves, a logger the
        // test can read, and the persisted component state a test can play prerendering with
        private static BunitContext PageContext(FakeScanRunQueries queries, out FakeTimeProvider clock, out FakeLogger<ScanActivity> logger, out BunitPersistentComponentState state)
        {
            BunitContext context = FluentTestContext.Create();
            clock = new FakeTimeProvider(Now);
            logger = new FakeLogger<ScanActivity>();
            context.Services.AddSingleton<IScanRunQueries>(queries);
            context.Services.AddSingleton<TimeProvider>(clock);
            context.Services.AddSingleton<ILogger<ScanActivity>>(logger);
            state = context.AddBunitPersistentComponentState();
            FluentTestContext.UseInteractiveServer(context);
            return context;
        }

        // PageContext's services with a navigation manager that holds the page's address updates back, as a circuit does
        // until the browser answers. Registered after bUnit's own, so the page and its query values both take it (Issue
        // 4a design, decision 11).
        private static BunitContext HeldPageContext(FakeScanRunQueries queries, HeldNavigationManager navigation)
        {
            BunitContext context = FluentTestContext.Create();
            context.Services.AddSingleton<NavigationManager>(navigation);
            context.Services.AddSingleton<IScanRunQueries>(queries);
            context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
            context.Services.AddSingleton<ILogger<ScanActivity>>(new FakeLogger<ScanActivity>());
            context.AddBunitPersistentComponentState();
            FluentTestContext.UseInteractiveServer(context);
            return context;
        }

        // Opens the page at this address, as the nav or a link does: the page takes its filters from the query string,
        // which bUnit supplies only from the address it is at
        private static IRenderedComponent<ScanActivity> Open(BunitContext context, string address)
        {
            context.Services.GetRequiredService<NavigationManager>().NavigateTo(address);
            return context.Render<ScanActivity>();
        }

        // Opens the page and waits until its first read shows this many rows
        private static IRenderedComponent<ScanActivity> WhenRead(BunitContext context, string address, int rows)
        {
            IRenderedComponent<ScanActivity> page = Open(context, address);
            page.WaitForState(() => Rows(page).Count == rows && page.FindAll(".fluent-skeleton").Count == 0);
            return page;
        }

        // Lets everything already queued on the page's dispatcher run, such as the rest of a read a test has just ended:
        // the dispatcher runs its work in order, so this empty work runs after it
        private static async Task AfterQueuedWorkAsync(BunitContext context)
        {
            await context.Renderer.Dispatcher.InvokeAsync(() => { });
        }

        // A run of this repository, Completed after 48 seconds at 05:00
        private static ScanRunRow CompletedRun(int id, int repositoryId)
        {
            return SampleScanRuns.Run(id, repositoryId, ScanRunStatus.Completed, At(5, 0, 0), At(5, 0, 48));
        }

        // This many Completed runs of ProblemApp, newest first, a minute apart
        private static ScanRunRow[] Runs(int count)
        {
            return Enumerable.Range(0, count)
                .Select(index => SampleScanRuns.Run(1000 - index, 4, ScanRunStatus.Completed, At(5, 0, 0).AddMinutes(-index), At(5, 0, 48).AddMinutes(-index)))
                .ToArray();
        }

        // A time on 2026-10-14, of Unspecified kind, as SQL Server gives a datetime2 back
        private static DateTime At(int hour, int minute, int second)
        {
            return new DateTime(2026, 10, 14, hour, minute, second, DateTimeKind.Unspecified);
        }

        // Picks an option in the repository select as Fluent's dropdown reports it: by the id of the option chosen
        private static void Choose(IRenderedComponent<ScanActivity> page, string label)
        {
            string id = page.FindAll("fluent-option").Single(option => TextOf(option) == label).Id!;
            page.Find("fluent-dropdown").TriggerEvent("ondropdownchange", new DropdownEventArgs { SelectedOptions = id });
        }

        private static void Press(IRenderedComponent<ScanActivity> page, string status)
        {
            Chips(page).Single(chip => TextOf(chip) == status).Click();
        }

        private static void NextPage(IRenderedComponent<ScanActivity> page)
        {
            page.Find(".fluent-paginator fluent-button[title='Go to next page']").Click();
        }

        private static string PaginatorText(IRenderedComponent<ScanActivity> page)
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

        private static IReadOnlyList<IElement> Chips(IRenderedComponent<ScanActivity> page)
        {
            return page.FindAll(".status-chips fluent-toggle-button").ToList();
        }

        private static IReadOnlyList<string> PressedChips(IRenderedComponent<ScanActivity> page)
        {
            return Chips(page).Where(chip => chip.HasAttribute("pressed")).Select(TextOf).ToList();
        }

        private static IReadOnlyList<string> Options(IRenderedComponent<ScanActivity> page)
        {
            return page.FindAll("fluent-option").Select(TextOf).ToList();
        }

        private static string SelectedOption(IRenderedComponent<ScanActivity> page)
        {
            return string.Join(", ", page.FindAll("fluent-option[selected]").Select(TextOf));
        }

        private static IReadOnlyList<IElement> Rows(IRenderedComponent<ScanActivity> page)
        {
            return page.FindAll("tbody tr").ToList();
        }

        private static IReadOnlyList<string> Names(IRenderedComponent<ScanActivity> page)
        {
            return Rows(page).Select(row => row.QuerySelector(".name")!.TextContent).ToList();
        }

        // The Status badge of every row
        private static IReadOnlyList<string> Badges(IRenderedComponent<ScanActivity> page)
        {
            return Rows(page).Select(row => TextOf(row.QuerySelectorAll("td")[2].QuerySelector("fluent-badge")!)).ToList();
        }

        // Each row's line under the name, by the name's tooltip, which holds the Azure DevOps ID
        private static IReadOnlyDictionary<string, string> ProjectLines(IRenderedComponent<ScanActivity> page)
        {
            return Rows(page)
                .Select(row => row.QuerySelector(".name")!)
                .ToDictionary(name => TooltipOf(page, name), name => name.ParentElement!.QuerySelector(".project")!.TextContent);
        }

        // The text of the tooltip anchored on an element
        private static string TooltipOf(IRenderedComponent<ScanActivity> page, IElement anchor)
        {
            return TextOf(page.Find($"fluent-tooltip[anchor='{anchor.Id}']"));
        }

        // Text as a person reads it: entities decoded, runs of spaces and line breaks as one space
        private static string TextOf(IRenderedComponent<ScanActivity> page)
        {
            return Regex.Replace(string.Join(" ", page.Nodes.Select(node => node.TextContent)), @"\s+", " ").Trim();
        }

        private static string TextOf(IElement element)
        {
            return Regex.Replace(element.TextContent, @"\s+", " ").Trim();
        }
    }
}
