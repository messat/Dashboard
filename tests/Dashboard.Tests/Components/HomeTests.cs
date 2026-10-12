using System;
using System.Linq;
using System.Threading.Tasks;
using Bunit;
using Dashboard.Components.Pages;
using Dashboard.Configuration;
using Dashboard.Data;
using Dashboard.Tests.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The home page's states (Issue 1 design, The home page): reading, the count, none, a failed read, and the queue
    [TestFixture]
    public class HomeTests
    {
        [Test]
        public void Render_ShowsTheHeading()
        {
            using (BunitContext context = HomeContext(new FakeRepositoryQueries(() => Task.FromResult(7))))
            {
                IRenderedComponent<Home> home = context.Render<Home>();

                Assert.That(home.Find("h1").TextContent, Is.EqualTo("Home"));
            }
        }

        [Test]
        public void Render_WhileReading_ShowsTheProgressRing()
        {
            TaskCompletionSource<int> read = new TaskCompletionSource<int>();
            using (BunitContext context = HomeContext(new FakeRepositoryQueries(() => read.Task)))
            {
                IRenderedComponent<Home> home = context.Render<Home>();

                Assert.That(TextOf(home), Does.Contain("Reading the scan database"));
                read.SetResult(7);
            }
        }

        [Test]
        public void Render_WithSevenRepositories_ShowsTheCount()
        {
            using (BunitContext context = HomeContext(new FakeRepositoryQueries(() => Task.FromResult(7))))
            {
                IRenderedComponent<Home> home = context.Render<Home>();

                home.WaitForAssertion(() => Assert.That(TextOf(home), Does.Contain("Scan database: 7 repositories")));
            }
        }

        [Test]
        public void Render_WithOneRepository_SaysRepository()
        {
            using (BunitContext context = HomeContext(new FakeRepositoryQueries(() => Task.FromResult(1))))
            {
                IRenderedComponent<Home> home = context.Render<Home>();

                home.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(home), Does.Contain("Scan database: 1 repository"));
                        Assert.That(TextOf(home), Does.Not.Contain("1 repositories"));
                    }
                });
            }
        }

        [Test]
        public void Render_WithNoRepositories_SaysTheScannerAddsThem()
        {
            using (BunitContext context = HomeContext(new FakeRepositoryQueries(() => Task.FromResult(0))))
            {
                IRenderedComponent<Home> home = context.Render<Home>();

                home.WaitForAssertion(() => Assert.That(TextOf(home), Does.Contain("Scan database: 0 repositories. The scanner adds a repository the first time it scans it")));
            }
        }

        [Test]
        public void Render_WhenTheReadFails_ShowsTheErrorBar()
        {
            using (BunitContext context = HomeContext(new FakeRepositoryQueries(() => throw new InvalidOperationException("The database went away"))))
            {
                IRenderedComponent<Home> home = context.Render<Home>();

                home.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(home), Does.Contain("Can't read the scan database right now. The error is in the log"));
                        Assert.That(TextOf(home), Does.Not.Contain("Scan database:"));
                    }
                });
            }
        }

        // Reloading after the database comes back reads again, rather than keeping the error (Issue 1 plan, Review Focus 5)
        [Test]
        public void Render_AfterAFailedRead_ReadsAgain()
        {
            FakeRepositoryQueries queries = new FakeRepositoryQueries(() => throw new InvalidOperationException("The database went away"), () => Task.FromResult(7));
            using (BunitContext context = HomeContext(queries))
            {
                IRenderedComponent<Home> failed = context.Render<Home>();
                failed.WaitForAssertion(() => Assert.That(TextOf(failed), Does.Contain("Can't read the scan database right now")));

                IRenderedComponent<Home> reloaded = context.Render<Home>();

                reloaded.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(TextOf(reloaded), Does.Contain("Scan database: 7 repositories"));
                        Assert.That(TextOf(reloaded), Does.Not.Contain("Can't read the scan database"));
                        Assert.That(queries.Calls, Is.EqualTo(2));
                    }
                });
            }
        }

        [Test]
        public void Render_Always_NamesTheQueue()
        {
            using (BunitContext context = HomeContext(new FakeRepositoryQueries(() => throw new InvalidOperationException("The database went away"))))
            {
                IRenderedComponent<Home> home = context.Render<Home>();

                Assert.That(TextOf(home), Does.Contain("Scan now sends to scan-ondemand"));
            }
        }

        // Fluent's context with the page's three services: the queries, the queue settings and a logger
        private static BunitContext HomeContext(FakeRepositoryQueries queries)
        {
            BunitContext context = FluentTestContext.Create();
            context.Services.AddSingleton<IRepositoryQueries>(queries);
            context.Services.AddSingleton(Options.Create(new QueueOptions { Name = "scan-ondemand", ConnectionString = "UseDevelopmentStorage=true" }));
            context.Services.AddSingleton<ILogger<Home>>(NullLogger<Home>.Instance);
            return context;
        }

        // The page's text as a person reads it, with HTML entities such as an apostrophe's decoded
        private static string TextOf(IRenderedComponent<Home> home)
        {
            return string.Join(" ", home.Nodes.Select(node => node.TextContent));
        }
    }
}
