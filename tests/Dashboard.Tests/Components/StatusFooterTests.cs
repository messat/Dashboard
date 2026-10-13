using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Bunit;
using Bunit.TestDoubles;
using Dashboard.Components.Layout;
using Dashboard.Configuration;
using Dashboard.Data;
using Dashboard.Tests.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The footer status strip, which took over the count Issue 1 put on the home page (Issue 2 design, decision 14 and
    // The footer): every state, one read per page view, and a reload reading again
    [TestFixture]
    public class StatusFooterTests
    {
        [Test]
        public void Render_WhileReading_SaysReading()
        {
            TaskCompletionSource<int> read = new TaskCompletionSource<int>();
            using (BunitContext context = FooterContext(new FakeRepositoryQueries(() => read.Task), out _, out _))
            {
                IRenderedComponent<StatusFooter> footer = context.Render<StatusFooter>();

                Assert.That(TextOf(footer), Does.Contain("Scan database: reading · Scan now sends to scan-ondemand"));
                read.SetResult(7);
            }
        }

        [Test]
        public void Render_WithSevenRepositories_ShowsTheCountAndTheQueue()
        {
            using (BunitContext context = FooterContext(new FakeRepositoryQueries(() => Task.FromResult(7)), out _, out _))
            {
                IRenderedComponent<StatusFooter> footer = context.Render<StatusFooter>();

                footer.WaitForAssertion(() => Assert.That(TextOf(footer), Does.Contain("Scan database: 7 repositories · Scan now sends to scan-ondemand")));
            }
        }

        [Test]
        public void Render_WithOneRepository_SaysRepository()
        {
            using (BunitContext context = FooterContext(new FakeRepositoryQueries(() => Task.FromResult(1)), out _, out _))
            {
                IRenderedComponent<StatusFooter> footer = context.Render<StatusFooter>();

                footer.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(footer), Does.Contain("Scan database: 1 repository · Scan now sends to scan-ondemand"));
                        Assert.That(TextOf(footer), Does.Not.Contain("1 repositories"));
                    }
                });
            }
        }

        [Test]
        public void Render_WithNoRepositories_SaysZero()
        {
            using (BunitContext context = FooterContext(new FakeRepositoryQueries(() => Task.FromResult(0)), out _, out _))
            {
                IRenderedComponent<StatusFooter> footer = context.Render<StatusFooter>();

                footer.WaitForAssertion(() => Assert.That(TextOf(footer), Does.Contain("Scan database: 0 repositories · Scan now sends to scan-ondemand")));
            }
        }

        // Never the page's message: a muted line and one Error log line, no message bar
        [Test]
        public void Render_WhenTheReadFails_SaysSoAndLogsOneError()
        {
            InvalidOperationException failure = new InvalidOperationException("The database went away");
            using (BunitContext context = FooterContext(new FakeRepositoryQueries(() => throw failure), out FakeLogger<StatusFooter> logger, out _))
            {
                IRenderedComponent<StatusFooter> footer = context.Render<StatusFooter>();

                footer.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(footer), Does.Contain("Scan database: can't be read right now · Scan now sends to scan-ondemand"));
                        Assert.That(logger.Collector.Count, Is.EqualTo(1));
                        Assert.That(logger.LatestRecord.Level, Is.EqualTo(LogLevel.Error));
                        Assert.That(logger.LatestRecord.Message, Is.EqualTo("Could not read the scan database for the footer"));
                        Assert.That(logger.LatestRecord.Exception, Is.SameAs(failure));
                    }
                });
            }
        }

        // A reload after the database comes back reads again, rather than keeping the failure
        [Test]
        public void Render_AfterAFailedRead_ReadsAgain()
        {
            FakeRepositoryQueries queries = new FakeRepositoryQueries(() => throw new InvalidOperationException("The database went away"), () => Task.FromResult(7));
            using (BunitContext context = FooterContext(queries, out _, out _))
            {
                IRenderedComponent<StatusFooter> failed = context.Render<StatusFooter>();
                failed.WaitForAssertion(() => Assert.That(TextOf(failed), Does.Contain("can't be read right now")));

                IRenderedComponent<StatusFooter> reloaded = context.Render<StatusFooter>();

                reloaded.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(reloaded), Does.Contain("Scan database: 7 repositories"));
                        Assert.That(queries.Calls, Is.EqualTo(2));
                    }
                });
            }
        }

        // Prerendering reads and persists what it found; the interactive render uses it, so a page view reads once
        [Test]
        public void Render_WithACountPersistedByPrerendering_DoesNotReadAgain()
        {
            FakeRepositoryQueries queries = new FakeRepositoryQueries(() => Task.FromResult(99));
            using (BunitContext context = FooterContext(queries, out _, out BunitPersistentComponentState state))
            {
                state.Persist(StatusFooter.PersistedStateKey, new StatusFooter.PersistedState(7, ReadFailed: false));

                IRenderedComponent<StatusFooter> footer = context.Render<StatusFooter>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(footer), Does.Contain("Scan database: 7 repositories"));
                    Assert.That(queries.Calls, Is.Zero);
                }
            }
        }

        // A failure found while prerendering is shown, not tried again, so one page view logs one Error line
        [Test]
        public void Render_WithAFailurePersistedByPrerendering_SaysSoWithoutReadingAgain()
        {
            FakeRepositoryQueries queries = new FakeRepositoryQueries(() => Task.FromResult(7));
            using (BunitContext context = FooterContext(queries, out FakeLogger<StatusFooter> logger, out BunitPersistentComponentState state))
            {
                state.Persist(StatusFooter.PersistedStateKey, new StatusFooter.PersistedState(RepositoryCount: null, ReadFailed: true));

                IRenderedComponent<StatusFooter> footer = context.Render<StatusFooter>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(TextOf(footer), Does.Contain("Scan database: can't be read right now"));
                    Assert.That(queries.Calls, Is.Zero);
                    Assert.That(logger.Collector.Count, Is.Zero);
                }
            }
        }

        // A state persisted before the read finished says nothing: the footer reads for itself
        [Test]
        public void Render_WithAnUnfinishedReadPersisted_ReadsForItself()
        {
            FakeRepositoryQueries queries = new FakeRepositoryQueries(() => Task.FromResult(7));
            using (BunitContext context = FooterContext(queries, out _, out BunitPersistentComponentState state))
            {
                state.Persist(StatusFooter.PersistedStateKey, new StatusFooter.PersistedState(RepositoryCount: null, ReadFailed: false));

                IRenderedComponent<StatusFooter> footer = context.Render<StatusFooter>();

                footer.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(footer), Does.Contain("Scan database: 7 repositories"));
                        Assert.That(queries.Calls, Is.EqualTo(1));
                    }
                });
            }
        }

        [Test]
        public void Render_WhenTheStateIsPersisted_SavesTheCount()
        {
            using (BunitContext context = FooterContext(new FakeRepositoryQueries(() => Task.FromResult(7)), out _, out BunitPersistentComponentState state))
            {
                IRenderedComponent<StatusFooter> footer = context.Render<StatusFooter>();
                footer.WaitForAssertion(() => Assert.That(TextOf(footer), Does.Contain("Scan database: 7 repositories")));

                state.TriggerOnPersisting();

                bool found = state.TryTake(StatusFooter.PersistedStateKey, out StatusFooter.PersistedState? saved);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(found, Is.True);
                    Assert.That(saved, Is.EqualTo(new StatusFooter.PersistedState(7, ReadFailed: false)));
                }
            }
        }

        // Fluent's context with the footer's services: the queries, the queue settings, a logger the test can read, and
        // the persisted component state a test can play prerendering with
        private static BunitContext FooterContext(FakeRepositoryQueries queries, out FakeLogger<StatusFooter> logger, out BunitPersistentComponentState state)
        {
            BunitContext context = FluentTestContext.Create();
            logger = new FakeLogger<StatusFooter>();
            context.Services.AddSingleton<IRepositoryQueries>(queries);
            context.Services.AddSingleton(Options.Create(new QueueOptions { Name = "scan-ondemand", ConnectionString = "UseDevelopmentStorage=true" }));
            context.Services.AddSingleton<ILogger<StatusFooter>>(logger);
            state = context.AddBunitPersistentComponentState();
            return context;
        }

        // The footer's text as a person reads it: entities decoded, runs of spaces and line breaks as one space
        private static string TextOf(IRenderedComponent<StatusFooter> footer)
        {
            return Regex.Replace(string.Join(" ", footer.Nodes.Select(node => node.TextContent)), @"\s+", " ");
        }
    }
}
