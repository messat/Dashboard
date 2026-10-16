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
    // The Home page: its one read, re-read every 10 seconds, and its states, loading, empty, error and read, as Repositories
    // has them (Issue 6 design, decisions 27 to 32)
    [TestFixture]
    public class HomeTests
    {
        private const string ReadFailedText = "Can't read the scan database right now. The error is in the log. Trying again every 10 seconds.";

        [Test]
        public void Render_ShowsTheTitleAndSubtitle()
        {
            using (BunitContext context = PageContext(FakeHomeQueries.Returning(SampleHome.Local()), out _, out _, out _))
            {
                IRenderedComponent<Home> home = context.Render<Home>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(home.Find("h1").TextContent, Is.EqualTo("Home"));
                    Assert.That(home.Find(".subtitle").TextContent, Is.EqualTo("How healthy your repositories are right now"));
                    Assert.That(home.FindAll(".toolbar"), Is.Empty);
                }
            }
        }

        // HomeLoading.dc.html: the cards shimmer, the page is marked busy, and the subtitle is the fixed text (decision 30)
        [Test]
        public void Render_WhileReading_ShowsTheLoadingStateMarkedBusy()
        {
            TaskCompletionSource<HomeOverview> read = new TaskCompletionSource<HomeOverview>();
            using (BunitContext context = PageContext(new FakeHomeQueries(() => read.Task), out _, out _, out _))
            {
                IRenderedComponent<Home> home = context.Render<Home>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(home.Find(".overview").GetAttribute("aria-busy"), Is.EqualTo("true"));
                    Assert.That(home.FindAll(".stat-card"), Has.Count.EqualTo(5));
                    Assert.That(home.FindAll("a.stat-card"), Is.Empty);
                    Assert.That(home.Find(".subtitle").TextContent, Is.EqualTo("How healthy your repositories are right now"));
                }

                read.SetResult(SampleHome.Local());
                home.WaitForAssertion(() => Assert.That(home.Find(".overview").HasAttribute("aria-busy"), Is.False));
            }
        }

        // HomeEmpty.dc.html: one panel in place of the cards, charts and list (decision 31)
        [Test]
        public void Render_WithNoRepositories_ShowsTheEmptyPanelOnly()
        {
            using (BunitContext context = PageContext(FakeHomeQueries.Returning(new HomeOverview(Array.Empty<RepositorySummary>(), 0, 0, 0)), out _, out _, out _))
            {
                IRenderedComponent<Home> home = context.Render<Home>();

                home.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(home.Find(".panel h2")), Is.EqualTo("Scan database: 0 repositories"));
                        Assert.That(TextOf(home.Find(".panel p")), Is.EqualTo("The scanner adds a repository the first time it scans it. The nightly job runs on its own; the charts and the Needs attention list fill in from the first run."));
                        Assert.That(home.FindAll(".panel svg"), Has.Count.EqualTo(1));
                        Assert.That(home.FindAll(".stat-card, .overview"), Is.Empty);
                        Assert.That(home.Find(".subtitle").TextContent, Is.EqualTo("How healthy your repositories are right now"));
                    }
                });
            }
        }

        // Repositories with nothing open are not the empty state: the page is drawn as usual, at zero (decision 31)
        [Test]
        public void Render_WithNothingOpen_ShowsTheCardsAtZero()
        {
            HomeOverview nothingOpen = SampleHome.Of(0, 0, 0, SampleHome.Repository(4, null), SampleHome.Repository(5, null));
            using (BunitContext context = PageContext(FakeHomeQueries.Returning(nothingOpen), out _, out _, out _))
            {
                IRenderedComponent<Home> home = context.Render<Home>();

                home.WaitForAssertion(() =>
                {
                    IElement openFindings = home.FindAll("a.stat-card").First();
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(openFindings.QuerySelector(".value")!), Is.EqualTo("0"));
                        Assert.That(TextOf(openFindings.QuerySelector(".line")!), Is.EqualTo("Nothing open"));
                        Assert.That(home.FindAll(".panel"), Is.Empty);
                    }
                });
            }
        }

        // Only the error bar: nothing is drawn half-done (decision 32; ChartSpec.dc.html)
        [Test]
        public void Render_WhenTheFirstReadFails_ShowsOnlyTheErrorBar()
        {
            InvalidOperationException failure = new InvalidOperationException("The database went away");
            using (BunitContext context = PageContext(new FakeHomeQueries(() => throw failure), out _, out FakeLogger<Home> logger, out _))
            {
                IRenderedComponent<Home> home = context.Render<Home>();

                home.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(home.Find("fluent-message-bar")), Does.Contain(ReadFailedText));
                        Assert.That(home.Find("fluent-message-bar").GetAttribute("intent"), Is.EqualTo("error"));
                        Assert.That(home.FindAll(".overview, .panel, .stat-card"), Is.Empty);
                        Assert.That(logger.Collector.Count, Is.EqualTo(1));
                        Assert.That(logger.LatestRecord.Level, Is.EqualTo(LogLevel.Error));
                        Assert.That(logger.LatestRecord.Message, Is.EqualTo("Could not read the scan database for the Home page"));
                        Assert.That(logger.LatestRecord.Exception, Is.SameAs(failure));
                    }
                });
            }
        }

        // A re-read that fails keeps the last figures under the bar, logs one Error for the outage however long it lasts,
        // and one Information when a read works again, which takes the bar away (decisions 29 and 32)
        [Test]
        public void ReRead_WhenItFails_KeepsTheFiguresWithTheBar_LogsOneErrorPerOutage_AndInformationWhenItReadsAgain()
        {
            FakeHomeQueries queries = new FakeHomeQueries(
                () => Task.FromResult(SampleHome.Local()),
                () => throw new InvalidOperationException("The database went away"),
                () => throw new InvalidOperationException("The database went away"),
                () => Task.FromResult(SampleHome.Local()));
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<Home> logger, out _))
            {
                IRenderedComponent<Home> home = context.Render<Home>();
                home.WaitForAssertion(() => Assert.That(home.FindAll("a.stat-card"), Has.Count.EqualTo(5)));

                clock.Advance(Home.ReReadInterval);
                home.WaitForAssertion(() => Assert.That(home.FindAll("fluent-message-bar"), Has.Count.EqualTo(1)));
                clock.Advance(Home.ReReadInterval);
                home.WaitForState(() => queries.ReadCalls == 3);

                home.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(home.Find("fluent-message-bar")), Does.Contain(ReadFailedText));
                        Assert.That(home.FindAll("a.stat-card"), Has.Count.EqualTo(5));
                        Assert.That(logger.Collector.Count, Is.EqualTo(1));
                    }
                });

                clock.Advance(Home.ReReadInterval);

                home.WaitForAssertion(() =>
                {
                    IReadOnlyList<FakeLogRecord> records = logger.Collector.GetSnapshot();
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(home.FindAll("fluent-message-bar"), Is.Empty);
                        Assert.That(records.Select(record => record.Level), Is.EqualTo(new[] { LogLevel.Error, LogLevel.Information }));
                        Assert.That(records[1].Message, Is.EqualTo("The Home page can read the scan database again"));
                    }
                });
            }
        }

        // Closing the page while its read runs cancels the read, and a cancelled read is not a failed one (decision 32)
        [Test]
        public async Task Dispose_DuringARead_CancelsItAndLogsNothing()
        {
            TaskCompletionSource<HomeOverview> read = new TaskCompletionSource<HomeOverview>();
            FakeHomeQueries queries = new FakeHomeQueries(() => read.Task);
            using (BunitContext context = PageContext(queries, out _, out FakeLogger<Home> logger, out _))
            {
                context.Render<Home>();

                await context.DisposeComponentsAsync();
                bool cancelled = queries.LastToken.IsCancellationRequested;
                read.SetCanceled(queries.LastToken);
                await context.Renderer.Dispatcher.InvokeAsync(() => { });

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(cancelled, Is.True, "The read was not cancelled when the page closed");
                    Assert.That(context.Renderer.UnhandledException.IsCompleted, Is.False, "Something the page did threw");
                    Assert.That(logger.Collector.Count, Is.Zero);
                }
            }
        }

        // Prerendering read and persisted the overview; the interactive render uses it, so a page view reads once (decision 29)
        [Test]
        public void Render_WithAPersistedState_ReadsNothing()
        {
            FakeHomeQueries queries = FakeHomeQueries.Returning(new HomeOverview(Array.Empty<RepositorySummary>(), 0, 0, 0));
            using (BunitContext context = PageContext(queries, out _, out _, out BunitPersistentComponentState state))
            {
                state.Persist(Home.PersistedStateKey, new Home.PersistedState(SampleHome.Local(), ReadFailed: false));

                IRenderedComponent<Home> home = context.Render<Home>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(home.FindAll("a.stat-card"), Has.Count.EqualTo(5));
                    Assert.That(queries.ReadCalls, Is.Zero);
                }
            }
        }

        // A failure found while prerendering is shown and already logged; the timer tries again
        [Test]
        public void Render_AfterAFailedPrerender_ShowsTheErrorWithoutReadingOrLogging()
        {
            FakeHomeQueries queries = FakeHomeQueries.Returning(SampleHome.Local());
            using (BunitContext context = PageContext(queries, out FakeTimeProvider clock, out FakeLogger<Home> logger, out BunitPersistentComponentState state))
            {
                state.Persist(Home.PersistedStateKey, new Home.PersistedState(Overview: null, ReadFailed: true));

                IRenderedComponent<Home> home = context.Render<Home>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(home.Find("fluent-message-bar")), Does.Contain(ReadFailedText));
                    Assert.That(queries.ReadCalls, Is.Zero);
                    Assert.That(logger.Collector.Count, Is.Zero);
                }

                clock.Advance(Home.ReReadInterval);

                home.WaitForAssertion(() => Assert.That(home.FindAll("a.stat-card"), Has.Count.EqualTo(5)));
            }
        }

        [Test]
        public void Render_WhenPersisting_SavesTheOverview()
        {
            HomeOverview overview = SampleHome.Local();
            using (BunitContext context = PageContext(FakeHomeQueries.Returning(overview), out _, out _, out BunitPersistentComponentState state))
            {
                IRenderedComponent<Home> home = context.Render<Home>();
                home.WaitForAssertion(() => Assert.That(home.FindAll("a.stat-card"), Has.Count.EqualTo(5)));

                state.TriggerOnPersisting();

                bool found = state.TryTake(Home.PersistedStateKey, out Home.PersistedState? saved);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(found, Is.True);
                    Assert.That(saved?.Overview?.Repositories, Is.EqualTo(overview.Repositories));
                    Assert.That(saved?.ReadFailed, Is.False);
                }
            }
        }

        // The bar chart is drawn from the read, with its spinner while the read runs (Issue 6 design, decisions 11 to 16 and 30)
        [Test]
        public void Render_ShowsTheBarChart()
        {
            TaskCompletionSource<HomeOverview> read = new TaskCompletionSource<HomeOverview>();
            using (BunitContext context = PageContext(new FakeHomeQueries(() => read.Task), out _, out _, out _))
            {
                IRenderedComponent<Home> home = context.Render<Home>();
                string loading = TextOf(home.Find("section[aria-label='Open findings per repository']"));

                read.SetResult(SampleHome.Local());

                home.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(loading, Does.Contain("Reading the scan database"));
                        Assert.That(home.FindAll(".charts section[aria-label='Open findings per repository'] .bar-row"), Has.Count.EqualTo(6));
                    }
                });
            }
        }

        // The donut sits beside the bar chart, in the same row (decision 28)
        [Test]
        public void Render_ShowsTheDonutBesideTheBarChart()
        {
            using (BunitContext context = PageContext(FakeHomeQueries.Returning(SampleHome.Local()), out _, out _, out _))
            {
                IRenderedComponent<Home> home = context.Render<Home>();

                home.WaitForAssertion(() => Assert.That(home.FindAll(".charts > section").Select(section => section.GetAttribute("aria-label")),
                    Is.EqualTo(new[] { "Open findings per repository", "Open findings by type" })));
            }
        }

        // Needs attention sits under the charts, across the page (decision 28)
        [Test]
        public void Render_ShowsNeedsAttentionUnderTheCharts()
        {
            using (BunitContext context = PageContext(FakeHomeQueries.Returning(SampleHome.Local()), out _, out _, out _))
            {
                IRenderedComponent<Home> home = context.Render<Home>();

                home.WaitForAssertion(() =>
                {
                    IReadOnlyList<string> parts = home.Find(".overview").Children.Select(part => part.GetAttribute("aria-label") ?? part.ClassName ?? string.Empty).ToList();
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(parts, Is.EqualTo(new[] { "cards", "charts", "Needs attention" }));
                        Assert.That(home.FindAll("section[aria-label='Needs attention'] a.line"), Has.Count.EqualTo(3));
                    }
                });
            }
        }

        // Fluent's context with the page's services: the queries, a clock at SampleHome.Now that only the test moves, a logger
        // the test can read, and the persisted component state a test can play prerendering with
        private static BunitContext PageContext(FakeHomeQueries queries, out FakeTimeProvider clock, out FakeLogger<Home> logger, out BunitPersistentComponentState state)
        {
            BunitContext context = FluentTestContext.Create();
            clock = new FakeTimeProvider(SampleHome.Now);
            logger = new FakeLogger<Home>();
            context.Services.AddSingleton<IHomeQueries>(queries);
            context.Services.AddSingleton<TimeProvider>(clock);
            context.Services.AddSingleton<ILogger<Home>>(logger);
            state = context.AddBunitPersistentComponentState();
            FluentTestContext.UseInteractiveServer(context);
            return context;
        }

        private static string TextOf(IElement element)
        {
            return Regex.Replace(element.TextContent, @"\s+", " ").Trim();
        }
    }
}
