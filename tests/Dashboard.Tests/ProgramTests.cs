using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Dashboard.Components.Pages;
using Dashboard.Components.Shared;
using Dashboard.Data;
using Dashboard.Queue;
using Dashboard.Tests.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Dashboard.Tests
{
    [TestFixture]
    public class ProgramTests
    {
        // Every run names its environment on the command line, so a shell's ASPNETCORE_ENVIRONMENT cannot bring in
        // appsettings.Development.json, and listens on a free port on this machine only. The database is never
        // contacted: the runs that get past the settings use fakes for the migration history and the queries.
        private static readonly string[] ValidArgs =
        {
            "--environment", "Test",
            "--urls", "http://127.0.0.1:0",
            "--Dashboard:Database:ConnectionString", @"Server=.\NOSUCHINSTANCE;Database=RepoScanner;Trusted_Connection=True;TrustServerCertificate=True",
            "--Dashboard:Queue:Name", "scan-test",
            "--Dashboard:Queue:ConnectionString", "UseDevelopmentStorage=true"
        };

        [Test]
        public async Task RunAsync_WhenStarted_ServesTheFluentHomePage()
        {
            ProbeResult result = new ProbeResult();
            int exitCode = 0;

            await CaptureConsoleAsync(async () => exitCode = await RunAsync(ValidArgs, Fakes(result)));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(exitCode, Is.Zero);
                Assert.That(result.Error, Is.Null);
                Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(result.Body, Does.Contain("Code Repo Analysis"));
                Assert.That(result.Body, Does.Contain("Microsoft.FluentUI.AspNetCore.Components.bundle.scp.css"));
                Assert.That(result.Body, Does.Not.Contain("bootstrap"));
                Assert.That(WebUtility.HtmlDecode(result.Body), Does.Contain("Scan database: 7 repositories · Scan now sends to scan-test"));
                Assert.That(result.Body, Does.Contain("css/tokens.css"));
                Assert.That(result.Body, Does.Contain("Open findings"));
                Assert.That(result.Body, Does.Contain("Last scan"));
            }
        }

        // A settings problem is fixed by changing settings, not code: one line, no stack trace, exit 2 (RepoScanner ADR-022)
        [Test]
        public async Task RunAsync_WithAWrongLogFormat_WritesOneLineAndReturnsTwo()
        {
            int exitCode = 0;

            string output = await CaptureConsoleAsync(async () => exitCode = await RunAsync(With("--Dashboard:Logging:Format", "Xml"), Fakes(probe: null)));

            IReadOnlyList<JsonElement> lines = LogLines.Read(output);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.InvalidConfiguration));
                Assert.That(lines, Has.Count.EqualTo(1));
                Assert.That(LogLines.Level(lines[0]), Is.EqualTo("Fatal"));
                Assert.That(LogLines.Message(lines[0]), Does.StartWith("Invalid configuration, dashboard not started"));
                Assert.That(LogLines.Message(lines[0]), Does.Contain("Dashboard:Logging:Format must be Text or Json"));
                Assert.That(output, Does.Not.Contain("   at "));
            }
        }

        // RepoScanner ADR-028: one JSON object per line outside Development, every property at the top level
        [Test]
        public async Task RunAsync_OutsideDevelopment_WritesEveryLineAsJson()
        {
            string output = await CaptureConsoleAsync(() => RunAsync(ValidArgs, Fakes(new ProbeResult())));

            IReadOnlyList<JsonElement> lines = LogLines.Read(output);
            Assert.That(lines.Any(line => LogLines.Message(line).StartsWith("Dashboard starting in", StringComparison.Ordinal)
                && LogLines.Value(line, "EnvironmentName") == "Test"), Is.True, output);
        }

        [Test]
        public async Task RunAsync_InDevelopment_WritesText()
        {
            string output = await CaptureConsoleAsync(() => RunAsync(With("--environment", "Development"), Fakes(new ProbeResult())));

            string[] lines = NonEmptyLines(output);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(lines, Has.None.StartsWith("{"));
                Assert.That(lines, Has.Some.Contains("Dashboard starting in Development"));
            }
        }

        // The address to open, which a person running the app locally needs: Microsoft.Hosting.Lifetime stays at
        // Information while the rest of Microsoft's logging is at Warning
        [Test]
        public async Task RunAsync_WhenStarted_LogsTheAddressItListensOn()
        {
            string output = await CaptureConsoleAsync(() => RunAsync(ValidArgs, Fakes(new ProbeResult())));

            IReadOnlyList<JsonElement> lines = LogLines.Read(output);
            Assert.That(lines.Any(line => LogLines.Message(line).StartsWith("Now listening on", StringComparison.Ordinal)
                && (LogLines.Value(line, "address") ?? string.Empty).StartsWith("http://127.0.0.1:", StringComparison.Ordinal)), Is.True, output);
        }

        // The scan database checked at start-up: its address, the migration it is at, and the queue Scan now sends to
        // are logged before anything is served (Issue 1 design, Start-up checks)
        [Test]
        public async Task RunAsync_WhenStarted_LogsTheDatabaseItsMigrationAndTheQueue()
        {
            string output = await CaptureConsoleAsync(() => RunAsync(ValidArgs, Fakes(new ProbeResult())));

            IReadOnlyList<JsonElement> lines = LogLines.Read(output);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(lines.Any(line => LogLines.Message(line).StartsWith("Scan database", StringComparison.Ordinal)
                    && LogLines.Value(line, "DatabaseServer") == @".\NOSUCHINSTANCE"
                    && LogLines.Value(line, "DatabaseName") == "RepoScanner"
                    && LogLines.Value(line, "MigrationId") == ScanDatabaseSchema.ExpectedMigration), Is.True, output);
                Assert.That(lines.Any(line => LogLines.Message(line).StartsWith("Scan requests go to", StringComparison.Ordinal)
                    && LogLines.Value(line, "QueueName") == "scan-test"), Is.True, output);
            }
        }

        // With a slow database the browser gets the spinner at once and the count when the read finishes, in the same
        // response, rather than a blank page for as long as the read takes (final review, Important 2)
        [Test]
        public async Task RunAsync_WhenTheReadIsSlow_StreamsReadingThenTheCount()
        {
            ProbeResult result = new ProbeResult();
            FakeRepositoryQueries slow = new FakeRepositoryQueries(async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500));
                return 7;
            });

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, WithFakes(result, FakeMigrationHistory.Returning(ScanDatabaseSchema.ExpectedMigration), slow)));

            string page = WebUtility.HtmlDecode(result.Body);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(page, Does.Contain("Scan database: reading"));
                Assert.That(page, Does.Contain("Scan database: 7 repositories"));
                Assert.That(page.IndexOf("Scan database: reading", StringComparison.Ordinal),
                    Is.LessThan(page.IndexOf("Scan database: 7 repositories", StringComparison.Ordinal)));
            }
        }

        // There is no browser while the page is prerendered, so the theme is applied only after the first interactive
        // render; a call during prerendering would log the Warning on every page view (Issue 2 plan, Review Focus 3)
        [Test]
        public async Task RunAsync_WhenStarted_DoesNotWarnAboutTheTheme()
        {
            string output = await CaptureConsoleAsync(() => RunAsync(ValidArgs, Fakes(new ProbeResult())));

            Assert.That(output, Does.Not.Contain("Could not apply the Blacklight theme"));
        }

        // A static file copied to the wrong folder renders no colours or a broken image while every component test passes
        // (Issue 2 plan, Review Focus 2)
        [Test]
        public async Task RunAsync_WhenStarted_ServesTheStylesheetAndTheLogo()
        {
            ProbeResult result = new ProbeResult();

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, Fakes(result, "/css/tokens.css", "/images/blacklight-logo.png")));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Statuses["/css/tokens.css"], Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(result.Statuses["/images/blacklight-logo.png"], Is.EqualTo(HttpStatusCode.OK), result.Error);
            }
        }

        // The footer is never the page's message: when it cannot read, the page is still served with its own content
        // (Issue 2 plan, Review Focus 4)
        [Test]
        public async Task RunAsync_WhenTheFooterCannotRead_StillServesThePage()
        {
            ProbeResult result = new ProbeResult();
            FakeRepositoryQueries failing = new FakeRepositoryQueries(() => throw new InvalidOperationException("The database went away"));

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, WithFakes(result, FakeMigrationHistory.Returning(ScanDatabaseSchema.ExpectedMigration), failing)));

            string page = WebUtility.HtmlDecode(result.Body);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(page, Does.Contain("Scan database: can't be read right now"));
                Assert.That(page, Does.Contain(">Home</h1>"));
            }
        }

        // Blazor focuses the first h1 after navigation: the page's own, from PageHeader, is the only one (Issue 2 plan,
        // Review Focus 1)
        [Test]
        public async Task RunAsync_WhenStarted_ServesExactlyOneHeading()
        {
            ProbeResult result = new ProbeResult();

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, Fakes(result)));

            Assert.That(Regex.Matches(result.Body, "<h1[ >]").Count, Is.EqualTo(1), result.Body);
        }

        // The Repositories page is served, prerendered from the fake list queries (Issue 3 design, decision 1)
        [Test]
        public async Task RunAsync_WhenStarted_ServesTheRepositoriesPage()
        {
            ProbeResult result = new ProbeResult();

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, Fakes(result, "/repositories")));

            Assert.That(result.Statuses["/repositories"], Is.EqualTo(HttpStatusCode.OK), result.Error);
        }

        // The status code alone missed a page that streamed its loading grid and then ended in the renderer's error
        // instead of the rows: the served body must hold the rows and no error (Issue 3 design, decisions 1 and 26)
        [Test]
        public async Task RunAsync_WhenStarted_ServesTheRepositoriesRows()
        {
            ProbeResult result = new ProbeResult();

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, Fakes(result, "/repositories")));

            string page = RepositoriesBody(result);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Statuses["/repositories"], Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(page, Does.Contain("victim-repo"));
                Assert.That(page, Does.Contain("DynamicsWorkbench"));
                Assert.That(page, Does.Contain("6 repositories"));
                Assert.That(page, Does.Not.Contain("renderer does not have a component"));
                Assert.That(page, Does.Not.Contain("<template type=\"error\">"));
            }
        }

        // A slow Home read streams too: the busy loading state first, then the cards, in the same response, with no renderer
        // error (Issue 6 design, decisions 29 and 30)
        [Test]
        public async Task RunAsync_WhenTheHomeReadIsSlow_StreamsTheLoadingStateThenTheCards()
        {
            ProbeResult result = new ProbeResult();
            FakeHomeQueries slow = new FakeHomeQueries(async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500));
                return new HomeOverview(SampleRepositories.Summaries(), 0, 0, 0);
            });

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, WithHomeQueries(Fakes(result), slow)));

            string page = WebUtility.HtmlDecode(result.Body);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(page, Does.Contain("aria-busy=\"true\""));
                Assert.That(page, Does.Contain("Repositories scanned"));
                Assert.That(page.IndexOf("aria-busy=\"true\"", StringComparison.Ordinal),
                    Is.LessThan(page.IndexOf("Repositories scanned", StringComparison.Ordinal)));
                Assert.That(page, Does.Not.Contain("renderer does not have a component"));
                Assert.That(page, Does.Not.Contain("<template type=\"error\">"));
            }
        }

        // A slow read is the path that streams: the loading grid first, then the rows, in the same response (Issue 3
        // design, decision 26)
        [Test]
        public async Task RunAsync_WhenTheListReadIsSlow_StreamsTheLoadingGridThenTheRows()
        {
            ProbeResult result = new ProbeResult();
            FakeRepositoryListQueries slow = new FakeRepositoryListQueries(async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500));
                return SampleRepositories.Summaries();
            });

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, WithListQueries(Fakes(result, "/repositories"), slow)));

            string page = RepositoriesBody(result);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Statuses["/repositories"], Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(page, Does.Contain("Reading the scan database"));
                Assert.That(page, Does.Contain("aria-busy=\"true\""));
                Assert.That(page, Does.Contain("victim-repo"));
                Assert.That(page, Does.Contain("DynamicsWorkbench"));
                Assert.That(page.IndexOf("Reading the scan database", StringComparison.Ordinal),
                    Is.LessThan(page.IndexOf("DynamicsWorkbench", StringComparison.Ordinal)));
                Assert.That(page, Does.Not.Contain("renderer does not have a component"));
                Assert.That(page, Does.Not.Contain("<template type=\"error\">"));
            }
        }

        // A slow read that fails streams the loading grid, then the read-failed bar in its place, and no renderer error
        // (Issue 3 design, decisions 25 and 26)
        [Test]
        public async Task RunAsync_WhenTheListReadIsSlowAndFails_StreamsTheLoadingGridThenTheError()
        {
            ProbeResult result = new ProbeResult();
            FakeRepositoryListQueries slow = new FakeRepositoryListQueries(async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500));
                throw new InvalidOperationException("The database went away");
            });

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, WithListQueries(Fakes(result, "/repositories"), slow)));

            string page = RepositoriesBody(result);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Statuses["/repositories"], Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(page, Does.Contain("aria-busy=\"true\""));
                Assert.That(TextOf(page), Does.Contain("Can't read the scan database right now. The error is in the log. Trying again every 10 seconds."));
                Assert.That(page, Does.Not.Contain("renderer does not have a component"));
                Assert.That(page, Does.Not.Contain("<template type=\"error\">"));
            }
        }

        // A slow read that finds no repositories streams the loading grid, then the empty text, and no renderer error
        // (Issue 3 design, decision 26)
        [Test]
        public async Task RunAsync_WhenTheListReadIsSlowAndEmpty_StreamsTheLoadingGridThenTheEmptyText()
        {
            ProbeResult result = new ProbeResult();
            FakeRepositoryListQueries slow = new FakeRepositoryListQueries(async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500));
                return Array.Empty<RepositorySummary>();
            });

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, WithListQueries(Fakes(result, "/repositories"), slow)));

            string page = RepositoriesBody(result);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Statuses["/repositories"], Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(page, Does.Contain("aria-busy=\"true\""));
                Assert.That(TextOf(page), Does.Contain("The scanner adds a repository the first time it scans it. Scan now appears on each row once a repository is here."));
                Assert.That(page, Does.Not.Contain("renderer does not have a component"));
                Assert.That(page, Does.Not.Contain("<template type=\"error\">"));
            }
        }

        // The Scan activity page as served holds its rows, its count and no renderer error, from the fake scan run queries
        // (Issue 4 design, decisions 1 and 16)
        [Test]
        public async Task RunAsync_WhenStarted_ServesTheScanActivityRows()
        {
            ProbeResult result = new ProbeResult();

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, Fakes(result, "/scans")));

            string page = ScansBody(result);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Statuses["/scans"], Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(page, Does.Contain("ProblemApp"));
                Assert.That(page, Does.Contain("Azure DevOps ID a10aaa4b-2a48-403e-81dd-8724f07b3f85"));
                Assert.That(page, Does.Contain("2 scan runs"));
                Assert.That(page, Does.Not.Contain("renderer does not have a component"));
                Assert.That(page, Does.Not.Contain("<template type=\"error\">"));
            }
        }

        // A slow read is the path that streams: the loading grid first, then the rows, in the same response, with the grid
        // first drawn in the first render (Issue 4 design, decision 16)
        [Test]
        public async Task RunAsync_WhenTheScanRunReadIsSlow_StreamsTheLoadingGridThenTheRows()
        {
            ProbeResult result = new ProbeResult();
            FakeScanRunQueries slow = new FakeScanRunQueries(async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500));
                return TwoRuns();
            });

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, WithScanRunQueries(Fakes(result, "/scans"), slow)));

            string page = ScansBody(result);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Statuses["/scans"], Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(page, Does.Contain("Reading the scan database"));
                Assert.That(page, Does.Contain("aria-busy=\"true\""));
                Assert.That(page, Does.Contain("Azure DevOps ID a10aaa4b-2a48-403e-81dd-8724f07b3f85"));
                Assert.That(page, Does.Contain("2 scan runs"));
                Assert.That(page.IndexOf("Reading the scan database", StringComparison.Ordinal),
                    Is.LessThan(page.IndexOf("ProblemApp", StringComparison.Ordinal)));
                Assert.That(page, Does.Not.Contain("renderer does not have a component"));
                Assert.That(page, Does.Not.Contain("<template type=\"error\">"));
            }
        }

        // Issue 3 found a FluentDataGrid first drawn in a streamed update ended the page in the renderer's error (55e584f); at
        // about 7 runs a night most views pass 50 runs within a week, so the paginator is drawn in the streamed update on most
        // real page views (Issue 4 design, decisions 13 and 16)
        [Test]
        public async Task RunAsync_WhenTheScanRunReadIsSlowAndPages_StreamsThePaginator()
        {
            ProbeResult result = new ProbeResult();
            FakeScanRunQueries slow = new FakeScanRunQueries(async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500));
                return FiftyRunsOfFiftyOne();
            });

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, WithScanRunQueries(Fakes(result, "/scans"), slow)));

            string page = ScansBody(result);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Statuses["/scans"], Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(page, Does.Contain("Reading the scan database"));
                Assert.That(page, Does.Contain("51 scan runs"));
                Assert.That(page.IndexOf("Reading the scan database", StringComparison.Ordinal),
                    Is.LessThan(page.IndexOf("51 scan runs", StringComparison.Ordinal)));
                Assert.That(page, Does.Contain("fluent-paginator"));
                Assert.That(page, Does.Not.Contain("renderer does not have a component"));
                Assert.That(page, Does.Not.Contain("<template type=\"error\">"));
            }
        }

        // The Findings page as served holds its rows, its count and no renderer error, from the fake finding queries (Issue 5
        // design, decisions 15 and 31)
        [Test]
        public async Task RunAsync_WhenStarted_ServesTheFindingsRows()
        {
            ProbeResult result = new ProbeResult();

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, Fakes(result, "/findings")));

            string page = FindingsBody(result);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Statuses["/findings"], Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(page, Does.Contain("SQL built from strings"));
                Assert.That(page, Does.Contain("Azure DevOps ID a10aaa4b-2a48-403e-81dd-8724f07b3f85"));
                Assert.That(page, Does.Contain("2 findings"));
                Assert.That(page, Does.Not.Contain("renderer does not have a component"));
                Assert.That(page, Does.Not.Contain("<template type=\"error\">"));
            }
        }

        // A slow read is the path that streams: the loading grid first, then the rows, in the same response, with the grid
        // first drawn in the first render (Issue 5 design, decision 31)
        [Test]
        public async Task RunAsync_WhenTheFindingsReadIsSlow_StreamsTheLoadingGridThenTheRows()
        {
            ProbeResult result = new ProbeResult();
            FakeFindingQueries slow = new FakeFindingQueries(async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500));
                return TwoFindings();
            });

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, WithFindingQueries(Fakes(result, "/findings"), slow)));

            string page = FindingsBody(result);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Statuses["/findings"], Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(page, Does.Contain("Reading the scan database"));
                Assert.That(page, Does.Contain("aria-busy=\"true\""));
                Assert.That(page, Does.Contain("Azure DevOps ID a10aaa4b-2a48-403e-81dd-8724f07b3f85"));
                Assert.That(page, Does.Contain("2 findings"));
                Assert.That(page.IndexOf("Reading the scan database", StringComparison.Ordinal),
                    Is.LessThan(page.IndexOf("SQL built from strings", StringComparison.Ordinal)));
                Assert.That(page, Does.Not.Contain("renderer does not have a component"));
                Assert.That(page, Does.Not.Contain("<template type=\"error\">"));
            }
        }

        // The paginator is drawn in the streamed update on a database with more than 50 findings, as Scan activity's is
        // (Issue 5 design, decisions 29 and 31)
        [Test]
        public async Task RunAsync_WhenTheFindingsReadIsSlowAndPages_StreamsThePaginator()
        {
            ProbeResult result = new ProbeResult();
            FakeFindingQueries slow = new FakeFindingQueries(async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500));
                return FiftyFindingsOfFiftyOne();
            });

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, WithFindingQueries(Fakes(result, "/findings"), slow)));

            string page = FindingsBody(result);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Statuses["/findings"], Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(page, Does.Contain("51 findings"));
                Assert.That(page.IndexOf("Reading the scan database", StringComparison.Ordinal),
                    Is.LessThan(page.IndexOf("51 findings", StringComparison.Ordinal)));
                Assert.That(page, Does.Contain("fluent-paginator"));
                Assert.That(page, Does.Not.Contain("renderer does not have a component"));
                Assert.That(page, Does.Not.Contain("<template type=\"error\">"));
            }
        }

        // The empty state, with its icon, first drawn in the streamed update too
        [Test]
        public async Task RunAsync_WhenTheFindingsReadIsSlowAndEmpty_StreamsTheLoadingGridThenTheEmptyText()
        {
            ProbeResult result = new ProbeResult();
            FakeFindingQueries slow = new FakeFindingQueries(async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500));
                return SampleFindings.PageOf(0);
            });

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, WithFindingQueries(Fakes(result, "/findings"), slow)));

            string page = FindingsBody(result);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Statuses["/findings"], Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(page, Does.Contain("Reading the scan database"));
                Assert.That(page, Does.Contain("No open findings"));
                Assert.That(TextOf(page), Does.Contain("Nothing is open across the 6 scanned repositories."));
                Assert.That(page.IndexOf("Reading the scan database", StringComparison.Ordinal),
                    Is.LessThan(page.IndexOf("No open findings", StringComparison.Ordinal)));
                Assert.That(page, Does.Not.Contain("renderer does not have a component"));
                Assert.That(page, Does.Not.Contain("<template type=\"error\">"));
            }
        }

        // A finding's own page as served holds its name, its cards and no renderer error, from the fake finding queries (Issue 5
        // design, decisions 34 to 38)
        [Test]
        public async Task RunAsync_WhenStarted_ServesAFindingsPage()
        {
            ProbeResult result = new ProbeResult();

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, Fakes(result, "/findings/40")));

            string page = BodyOf(result, "/findings/40");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Statuses["/findings/40"], Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(page, Does.Match(@"<h1[^>]*>SQL built from strings"));
                Assert.That(page, Does.Contain("Finding 40"));
                Assert.That(page, Does.Contain("ProblemApp"));
                Assert.That(page, Does.Contain("Why it matters"));
                Assert.That(page, Does.Contain("Newest first. Times are UTC in the tooltip."));
                Assert.That(page, Does.Not.Contain("renderer does not have a component"));
                Assert.That(page, Does.Not.Contain("<template type=\"error\">"));
            }
        }

        // A slow read is the path that streams: the spinner first, then the finding, in the same response, with the spinner,
        // the badges and the links first drawn in the streamed update (Issue 5 design, decision 38)
        [Test]
        public async Task RunAsync_WhenTheFindingReadIsSlow_StreamsTheSpinnerThenTheFinding()
        {
            ProbeResult result = new ProbeResult();
            FakeFindingQueries slow = new FakeFindingQueries().WithDetails(async _ =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500));
                return SampleFindings.Detail(40, 4, Severity.Critical);
            });

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, WithFindingQueries(Fakes(result, "/findings/40"), slow)));

            string page = BodyOf(result, "/findings/40");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Statuses["/findings/40"], Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(page, Does.Contain("Reading the scan database"));
                Assert.That(page, Does.Contain("aria-busy=\"true\""));
                Assert.That(page, Does.Match(@"<h1[^>]*>SQL built from strings"));
                Assert.That(page.IndexOf("Reading the scan database", StringComparison.Ordinal),
                    Is.LessThan(page.IndexOf("SQL built from strings", StringComparison.Ordinal)));
                Assert.That(page, Does.Not.Contain("renderer does not have a component"));
                Assert.That(page, Does.Not.Contain("<template type=\"error\">"));
            }
        }

        // An Id no finding has is served as the page that says so, first drawn in the streamed update when the read is slow
        [Test]
        public async Task RunAsync_WhenTheFindingIsUnknown_ServesNotFound()
        {
            ProbeResult result = new ProbeResult();
            FakeFindingQueries slow = new FakeFindingQueries().WithDetails(async _ =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500));
                return null;
            });

            await CaptureConsoleAsync(() => RunAsync(ValidArgs, WithFindingQueries(Fakes(result, "/findings/9999"), slow)));

            string page = BodyOf(result, "/findings/9999");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Statuses["/findings/9999"], Is.EqualTo(HttpStatusCode.OK), result.Error);
                Assert.That(page, Does.Contain("No finding with ID 9999"));
                Assert.That(page, Does.Contain("Back to Findings"));
                Assert.That(page, Does.Not.Contain("renderer does not have a component"));
                Assert.That(page, Does.Not.Contain("<template type=\"error\">"));
            }
        }

        // The address the finding's page goes back to is one per circuit, since each person has their own list in their own
        // tab: the same within a circuit and not shared between two (Issue 5 design, decision 35)
        [Test]
        public void CreateBuilder_RegistersFindingsListAddressPerCircuit()
        {
            using (WebApplication app = Program.CreateBuilder(ValidArgs).Build())
            {
                using (IServiceScope first = app.Services.CreateScope())
                using (IServiceScope second = app.Services.CreateScope())
                {
                    FindingsListAddress inFirst = first.ServiceProvider.GetRequiredService<FindingsListAddress>();

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(first.ServiceProvider.GetRequiredService<FindingsListAddress>(), Is.SameAs(inFirst));
                        Assert.That(second.ServiceProvider.GetRequiredService<FindingsListAddress>(), Is.Not.SameAs(inFirst));
                    }
                }
            }
        }

        // Scan now sends through the one QueueClient, and the page's button shares one ScanNow (Issue 3 design,
        // decision 19)
        [Test]
        public void CreateBuilder_RegistersScanNowOnce()
        {
            using (WebApplication app = Program.CreateBuilder(ValidArgs).Build())
            {
                IScanNow first = app.Services.GetRequiredService<IScanNow>();
                IScanNow second = app.Services.GetRequiredService<IScanNow>();
                ScanRequestSender firstSender = app.Services.GetRequiredService<ScanRequestSender>();
                ScanRequestSender secondSender = app.Services.GetRequiredService<ScanRequestSender>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(first, Is.InstanceOf<ScanNow>());
                    Assert.That(second, Is.SameAs(first));
                    Assert.That(secondSender, Is.SameAs(firstSender));
                }
            }
        }

        // The Scan activity page's read is one object for every circuit, since it holds nothing per call: each call makes
        // its own context (Issue 4 design, decision 9)
        [Test]
        public void CreateBuilder_RegistersScanRunQueriesOnce()
        {
            using (WebApplication app = Program.CreateBuilder(ValidArgs).Build())
            {
                IScanRunQueries first = app.Services.GetRequiredService<IScanRunQueries>();
                IScanRunQueries second = app.Services.GetRequiredService<IScanRunQueries>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(first, Is.InstanceOf<ScanRunQueries>());
                    Assert.That(second, Is.SameAs(first));
                }
            }
        }

        // The Home page's read is one object for every circuit, as the other pages' reads are: each call makes its own
        // context, and the clock it reads is the one registered for the whole app (Issue 6 design, decision 3)
        [Test]
        public void CreateBuilder_RegistersHomeQueriesOnce()
        {
            using (WebApplication app = Program.CreateBuilder(ValidArgs).Build())
            {
                IHomeQueries first = app.Services.GetRequiredService<IHomeQueries>();
                IHomeQueries second = app.Services.GetRequiredService<IHomeQueries>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(first, Is.InstanceOf<HomeQueries>());
                    Assert.That(second, Is.SameAs(first));
                }
            }
        }

        // The Findings page's read is one object for every circuit, since it holds nothing per call: each call makes its own
        // context, and the clock it reads is the one registered for the whole app (Issue 5 design, decision 11)
        [Test]
        public void CreateBuilder_RegistersFindingQueriesOnce()
        {
            using (WebApplication app = Program.CreateBuilder(ValidArgs).Build())
            {
                IFindingQueries first = app.Services.GetRequiredService<IFindingQueries>();
                IFindingQueries second = app.Services.GetRequiredService<IFindingQueries>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(first, Is.InstanceOf<FindingQueries>());
                    Assert.That(second, Is.SameAs(first));
                }
            }
        }

        // The triage writes are one object for every circuit, as the reads are: each call makes its own context. The name they
        // save is the Windows account's, read by one LocalTriageActor (Issue 5 design, decisions 2 and 40).
        [Test]
        public void CreateBuilder_RegistersTheTriageServicesOnce()
        {
            using (WebApplication app = Program.CreateBuilder(ValidArgs).Build())
            {
                IFindingTriage first = app.Services.GetRequiredService<IFindingTriage>();
                IFindingTriage second = app.Services.GetRequiredService<IFindingTriage>();
                ITriageActor firstActor = app.Services.GetRequiredService<ITriageActor>();
                ITriageActor secondActor = app.Services.GetRequiredService<ITriageActor>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(first, Is.InstanceOf<FindingTriage>());
                    Assert.That(second, Is.SameAs(first));
                    Assert.That(firstActor, Is.InstanceOf<LocalTriageActor>());
                    Assert.That(secondActor, Is.SameAs(firstActor));
                    Assert.That(app.Services.GetServices<IFindingTriage>().Count(), Is.EqualTo(1));
                    Assert.That(app.Services.GetServices<ITriageActor>().Count(), Is.EqualTo(1));
                }
            }
        }

        // A page view's persisted state travels back over the circuit's own connection when the circuit starts, and SignalR
        // closes a connection whose message is over its limit, 32 KB unless raised. A page of 50 findings is about 30 KB as the
        // grid reads them, once protected and encoded about 43 KB, so with the default the Findings page's circuit closed as it
        // started and nothing on the page worked: found by hand against the local database on 2026-10-15 (Issue 5 design,
        // decision 30)
        [Test]
        public void CreateBuilder_RaisesTheCircuitMessageLimit()
        {
            using (WebApplication app = Program.CreateBuilder(ValidArgs).Build())
            {
                // The hub of Blazor's circuits is internal to its assembly, so its options are found by name
                Type componentHub = typeof(Microsoft.AspNetCore.Components.Server.CircuitOptions).Assembly
                    .GetType("Microsoft.AspNetCore.Components.Server.ComponentHub", throwOnError: true)!;
                object options = app.Services.GetRequiredService(typeof(IOptions<>).MakeGenericType(typeof(HubOptions<>).MakeGenericType(componentHub)));
                HubOptions hubOptions = (HubOptions)options.GetType().GetProperty("Value")!.GetValue(options)!;

                Assert.That(hubOptions.MaximumReceiveMessageSize, Is.EqualTo(Program.MaximumCircuitMessageBytes));
            }
        }

        // The limit holds a full page of ASCII findings at every maximum: 50 findings with every text at its column's length, in
        // ASCII letters, written as JSON, protected (about 100 bytes more) and encoded as base64 (a third more), which is what
        // the circuit sends back, about 290 KB. Not every page the database can give: JSON escapes text outside ASCII, and
        // <>&'"+, as 6 bytes a character, which at every maximum comes to about 1.5 MB (Issue 5 design, Known limitations).
        [Test]
        public void MaximumCircuitMessageBytes_HoldsAFullPageOfAsciiFindingsAtEveryMaximum()
        {
            FindingRow widest = new FindingRow(
                int.MaxValue,
                int.MaxValue,
                Guid.NewGuid(),
                new string('p', 256),
                new string('n', 256),
                Severity.Critical,
                ScannerType.Package,
                new string('r', 10),
                new string('f', 1024),
                int.MaxValue,
                new string('k', 256),
                new string('v', 64),
                new string('a', 2048),
                DateTime.MaxValue,
                DateTime.MaxValue,
                FindingState.Suppressed,
                DateTime.MaxValue);
            Findings.PersistedState state = new Findings.PersistedState(
                new FindingPage(Enumerable.Repeat(widest, 50).ToArray(), 51, 51),
                SampleScanRuns.Options(),
                ReadFailed: false);

            int json = JsonSerializer.SerializeToUtf8Bytes(state).Length;

            long sent = (json + 100) * 4 / 3;
            Assert.That(sent, Is.LessThan(Program.MaximumCircuitMessageBytes));
        }

        // The Repositories page's read takes the app's clock now, so its open count and the Findings page agree on what is
        // open (Issue 5 design, decision 10): the container must still be able to build it
        [Test]
        public void CreateBuilder_ResolvesRepositoryListQueriesWithTheClock()
        {
            using (WebApplication app = Program.CreateBuilder(ValidArgs).Build())
            {
                Assert.That(app.Services.GetRequiredService<IRepositoryListQueries>(), Is.InstanceOf<RepositoryListQueries>());
            }
        }

        // The dashboard makes no Azure DevOps call and holds no PAT: nothing that could make an HTTP call is registered
        // (Issue 3 design, decision 30; criterion 4)
        [Test]
        public void CreateBuilder_RegistersNoHttpClient()
        {
            using (WebApplication app = Program.CreateBuilder(ValidArgs).Build())
            {
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(app.Services.GetService<IHttpClientFactory>(), Is.Null);
                    Assert.That(app.Services.GetService<HttpClient>(), Is.Null);
                }
            }
        }

        // A RepoScanner migration the dashboard has not been checked against: one line saying what to do, exit 1
        // (Issue 1 design, decisions 10 to 12)
        [Test]
        public async Task RunAsync_WhenTheSchemaDoesNotMatch_WritesOneLineAndReturnsOne()
        {
            int exitCode = 0;
            Action<IServiceCollection> fakes = WithFakes(probe: null, FakeMigrationHistory.Returning("20261001000000_AddSuppressionIndex"), SevenRepositories());

            string output = await CaptureConsoleAsync(async () => exitCode = await RunAsync(ValidArgs, fakes));

            IReadOnlyList<JsonElement> lines = LogLines.Read(output);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Failure));
                Assert.That(lines, Has.Count.EqualTo(1));
                Assert.That(LogLines.Level(lines[0]), Is.EqualTo("Fatal"));
                Assert.That(LogLines.Message(lines[0]), Does.StartWith("Scan database schema does not match, dashboard not started"));
                Assert.That(LogLines.Message(lines[0]), Does.Contain("20261001000000_AddSuppressionIndex"));
                Assert.That(LogLines.Message(lines[0]), Does.Contain(ScanDatabaseSchema.ExpectedMigration));
                Assert.That(output, Does.Not.Contain("   at "));
            }
        }

        [Test]
        public async Task RunAsync_WhenTheDatabaseIsUnreachable_WritesOneLineAndReturnsOne()
        {
            int exitCode = 0;
            ScanDatabaseUnavailableException unreachable = new ScanDatabaseUnavailableException(@".\NOSUCHINSTANCE/RepoScanner: A network-related error occurred", new InvalidOperationException("inner"));
            Action<IServiceCollection> fakes = WithFakes(probe: null, FakeMigrationHistory.Throwing(unreachable), SevenRepositories());

            string output = await CaptureConsoleAsync(async () => exitCode = await RunAsync(ValidArgs, fakes));

            IReadOnlyList<JsonElement> lines = LogLines.Read(output);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Failure));
                Assert.That(lines, Has.Count.EqualTo(1));
                Assert.That(LogLines.Level(lines[0]), Is.EqualTo("Fatal"));
                Assert.That(LogLines.Message(lines[0]), Does.StartWith("Scan database unreachable, dashboard not started"));
                Assert.That(LogLines.Message(lines[0]), Does.Contain("A network-related error occurred"));
                Assert.That(output, Does.Not.Contain("   at "));
            }
        }

        // A typo in a number in the connection string is a wrong setting like any other: one line, exit 2, no stack trace
        // (final review, Important 1)
        [Test]
        public async Task RunAsync_WithAWordWhereTheConnectionStringWantsANumber_WritesOneLineAndReturnsTwo()
        {
            int exitCode = 0;
            string[] args = With("--Dashboard:Database:ConnectionString", @"Server=.\SQLEXPRESS;Database=RepoScanner;Connect Timeout=30s");

            string output = await CaptureConsoleAsync(async () => exitCode = await RunAsync(args, Fakes(probe: null)));

            IReadOnlyList<JsonElement> lines = LogLines.Read(output);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.InvalidConfiguration));
                Assert.That(lines, Has.Count.EqualTo(1));
                Assert.That(LogLines.Message(lines[0]), Does.StartWith("Invalid configuration, dashboard not started"));
                Assert.That(output, Does.Not.Contain("   at "));
            }
        }

        // Anything unexpected is logged with its full exception, so it can be diagnosed, and exits 1
        [Test]
        public async Task RunAsync_WhenSomethingUnexpectedFails_LogsItInFullAndReturnsOne()
        {
            int exitCode = 0;
            Action<IServiceCollection> fakes = WithFakes(probe: null, FakeMigrationHistory.Throwing(new InvalidOperationException("A bug")), SevenRepositories());

            string output = await CaptureConsoleAsync(async () => exitCode = await RunAsync(ValidArgs, fakes));

            IReadOnlyList<JsonElement> lines = LogLines.Read(output);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.Failure));
                Assert.That(lines, Has.Count.EqualTo(1));
                Assert.That(LogLines.Level(lines[0]), Is.EqualTo("Fatal"));
                Assert.That(LogLines.Message(lines[0]), Is.EqualTo("Dashboard failed"));
                Assert.That(LogLines.Value(lines[0], "@x"), Does.Contain("InvalidOperationException: A bug"));
            }
        }

        // Each settings group is checked on its own, so two wrong at once still make one line (as the enqueuer). Both
        // are blanked on the command line, since appsettings.json gives the queue a name and a developer's environment
        // may hold the connection string.
        [Test]
        public async Task RunAsync_WithTwoSettingsMissing_WritesOneLineAndReturnsTwo()
        {
            int exitCode = 0;
            string[] args = With("--Dashboard:Database:ConnectionString", "", "--Dashboard:Queue:Name", "");

            string output = await CaptureConsoleAsync(async () => exitCode = await RunAsync(args, Fakes(probe: null)));

            IReadOnlyList<JsonElement> lines = LogLines.Read(output);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(exitCode, Is.EqualTo(ExitCodes.InvalidConfiguration));
                Assert.That(lines, Has.Count.EqualTo(1));
                Assert.That(LogLines.Message(lines[0]), Does.StartWith("Invalid configuration, dashboard not started"));
                Assert.That(LogLines.Message(lines[0]), Does.Contain("Dashboard:Database:ConnectionString is required"));
                Assert.That(LogLines.Message(lines[0]), Does.Contain("QueueOptions"));
            }
        }

        // ValidArgs followed by extra settings: a repeated key's last value wins, for the host and the start-up logger
        private static string[] With(params string[] extra)
        {
            return ValidArgs.Concat(extra).ToArray();
        }

        // The probe, when given, and fakes for the migration history and every query, so no run reaches a database
        private static Action<IServiceCollection> WithFakes(ProbeResult? probe, IMigrationHistory history, IRepositoryQueries queries, params string[] alsoGet)
        {
            return services =>
            {
                if (probe is not null)
                {
                    HomePageProbe.Register(services, probe, alsoGet);
                }

                // Registered after Program's own, so these are the ones resolved
                services.AddSingleton<IMigrationHistory>(history);
                services.AddSingleton<IRepositoryQueries>(queries);
                services.AddSingleton<IRepositoryListQueries>(FakeRepositoryListQueries.Returning(SampleRepositories.Summaries()));
                services.AddSingleton<IHomeQueries>(FakeHomeQueries.Returning(new HomeOverview(SampleRepositories.Summaries(), 0, 0, 0)));
                services.AddSingleton<IScanRunQueries>(FakeScanRunQueries.Returning(TwoRuns()));
                services.AddSingleton<IFindingQueries>(FakeFindingQueries.Returning(TwoFindings()).WithDetail(SampleFindings.Detail(40, 4, Severity.Critical)));
                services.AddSingleton<IFindingTriage>(new FakeFindingTriage());
            };
        }

        // The usual fakes: the database at the expected migration, with seven repositories, as the local one has
        private static Action<IServiceCollection> Fakes(ProbeResult? probe, params string[] alsoGet)
        {
            return WithFakes(probe, FakeMigrationHistory.Returning(ScanDatabaseSchema.ExpectedMigration), SevenRepositories(), alsoGet);
        }

        // The given fakes, then these Home queries, registered last so they are the ones the Home page resolves
        private static Action<IServiceCollection> WithHomeQueries(Action<IServiceCollection> fakes, IHomeQueries homeQueries)
        {
            return services =>
            {
                fakes(services);
                services.AddSingleton<IHomeQueries>(homeQueries);
            };
        }

        // The given fakes, then these list queries, registered last so they are the ones the Repositories page resolves
        private static Action<IServiceCollection> WithListQueries(Action<IServiceCollection> fakes, IRepositoryListQueries listQueries)
        {
            return services =>
            {
                fakes(services);
                services.AddSingleton<IRepositoryListQueries>(listQueries);
            };
        }

        // The given fakes, then these scan run queries, registered last so they are the ones the Scan activity page resolves
        private static Action<IServiceCollection> WithScanRunQueries(Action<IServiceCollection> fakes, IScanRunQueries scanRunQueries)
        {
            return services =>
            {
                fakes(services);
                services.AddSingleton<IScanRunQueries>(scanRunQueries);
            };
        }

        // The given fakes, then these finding queries, registered last so they are the ones the Findings page resolves
        private static Action<IServiceCollection> WithFindingQueries(Action<IServiceCollection> fakes, IFindingQueries findingQueries)
        {
            return services =>
            {
                fakes(services);
                services.AddSingleton<IFindingQueries>(findingQueries);
            };
        }

        // The Repositories page as served, decoded, or the probe's own failure when it was not fetched
        private static string RepositoriesBody(ProbeResult result)
        {
            return result.Bodies.TryGetValue("/repositories", out string? body) ? WebUtility.HtmlDecode(body) : result.Error ?? string.Empty;
        }

        // The Scan activity page as served, decoded, or the probe's own failure when it was not fetched
        private static string ScansBody(ProbeResult result)
        {
            return result.Bodies.TryGetValue("/scans", out string? body) ? WebUtility.HtmlDecode(body) : result.Error ?? string.Empty;
        }

        // The Findings page as served, decoded, or the probe's own failure when it was not fetched
        private static string FindingsBody(ProbeResult result)
        {
            return BodyOf(result, "/findings");
        }

        // The page at this path as served, decoded, or the probe's own failure when it was not fetched
        private static string BodyOf(ProbeResult result, string path)
        {
            return result.Bodies.TryGetValue(path, out string? body) ? WebUtility.HtmlDecode(body) : result.Error ?? string.Empty;
        }

        // Two findings of the sample repositories: ProblemApp's Critical code pattern and DynamicsWorkbench's Low secret, the
        // worst first
        private static FindingPage TwoFindings()
        {
            FindingRow secret = SampleFindings.Row(1, 5, Severity.Low) with
            {
                ScannerType = ScannerType.Secret,
                RuleId = "SEC007",
                FilePath = "src/App/appsettings.json",
                LineNumber = 14
            };
            return SampleFindings.PageOf(2, SampleFindings.Row(2, 4, Severity.Critical), secret);
        }

        // The first page of 51 findings: 50 of ProblemApp, each its own Id, with 51 matching and 51 in all, so the paginator
        // shows
        private static FindingPage FiftyFindingsOfFiftyOne()
        {
            FindingRow[] rows = Enumerable.Range(0, 50)
                .Select(index => SampleFindings.Row(1000 - index, 4))
                .ToArray();
            return new FindingPage(rows, 51, 51);
        }

        // Two runs of the sample repositories: ProblemApp's Completed and DynamicsWorkbench's Running, the newest first
        private static ScanRunPage TwoRuns()
        {
            return SampleScanRuns.PageOf(
                2,
                SampleScanRuns.Run(2, 5, ScanRunStatus.Running, new DateTime(2026, 10, 14, 11, 59, 0, DateTimeKind.Unspecified), null),
                SampleScanRuns.Run(1, 4, ScanRunStatus.Completed, new DateTime(2026, 10, 14, 5, 0, 0, DateTimeKind.Unspecified), new DateTime(2026, 10, 14, 5, 0, 48, DateTimeKind.Unspecified)));
        }

        // The first page of 51 runs: 50 Completed runs of ProblemApp, newest first, a minute apart, with 51 matching and 51 in
        // all, so the paginator shows
        private static ScanRunPage FiftyRunsOfFiftyOne()
        {
            ScanRunRow[] rows = Enumerable.Range(0, 50)
                .Select(index => SampleScanRuns.Run(
                    1000 - index,
                    4,
                    ScanRunStatus.Completed,
                    new DateTime(2026, 10, 14, 5, 0, 0, DateTimeKind.Unspecified).AddMinutes(-index),
                    new DateTime(2026, 10, 14, 5, 0, 48, DateTimeKind.Unspecified).AddMinutes(-index)))
                .ToArray();
            return new ScanRunPage(rows, 51, 51);
        }

        // The served page's text as a person reads it: tags left out, runs of spaces and line breaks as one space, so a
        // sentence split by <strong> reads whole
        private static string TextOf(string page)
        {
            return Regex.Replace(Regex.Replace(page, "<[^>]*>", string.Empty), @"\s+", " ");
        }

        private static FakeRepositoryQueries SevenRepositories()
        {
            return new FakeRepositoryQueries(() => Task.FromResult(7));
        }

        // Program.RunAsync with a timeout that only stops a run that hangs: a probe stops a run that serves
        private static async Task<int> RunAsync(string[] args, Action<IServiceCollection>? configureServices)
        {
            using (CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
            {
                return await Program.RunAsync(args, configureServices, timeout.Token);
            }
        }

        // The lines of text output, without the blank ones
        private static string[] NonEmptyLines(string output)
        {
            return output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        }

        // Runs the given code with the console redirected, and returns everything it wrote
        private static async Task<string> CaptureConsoleAsync(Func<Task> action)
        {
            TextWriter originalOut = Console.Out;

            using (StringWriter output = new StringWriter())
            {
                Console.SetOut(output);
                try
                {
                    await action();
                }
                finally
                {
                    Console.SetOut(originalOut);
                }

                return output.ToString();
            }
        }
    }
}
