using System;
using Bunit;
using Dashboard.Components.Overview;
using Dashboard.Components.Pages;
using Dashboard.Components.Shared;
using Dashboard.Data;
using Dashboard.Tests.Data;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // Every address on Home, written in one place with the keys and names the Findings page and Scan activity read, and
    // read back by those pages themselves, so the two sides cannot drift (Issue 6 design, decision 10)
    [TestFixture]
    public class HomeLinksTests
    {
        [TestCase(null, null, null, "/findings")]
        [TestCase(null, Severity.Critical, null, "/findings?severity=Critical")]
        [TestCase(4, Severity.High, null, "/findings?repo=4&severity=High")]
        [TestCase(4, null, null, "/findings?repo=4")]
        [TestCase(null, null, ScannerType.CodePattern, "/findings?type=CodePattern")]
        public void Findings_WritesEachFilterInOrder(int? repositoryId, Severity? severity, ScannerType? type, string expected)
        {
            Assert.That(HomeLinks.Findings(repositoryId, severity, type), Is.EqualTo(expected));
        }

        [TestCase(null, "/scans")]
        [TestCase(1, "/scans?repo=1")]
        public void Scans_WritesTheRepository(int? repositoryId, string expected)
        {
            Assert.That(HomeLinks.Scans(repositoryId), Is.EqualTo(expected));
        }

        [Test]
        public void Repositories_IsTheRepositoriesPage()
        {
            Assert.That(HomeLinks.Repositories, Is.EqualTo("/repositories"));
        }

        // The Findings page, opened at Home's address, reads the filters Home meant
        [Test]
        public void Findings_IsReadBackByTheFindingsPage()
        {
            FakeFindingQueries queries = FakeFindingQueries.Returning(SampleFindings.PageOf(1, SampleFindings.Row(1, 4)));
            using (BunitContext context = FluentTestContext.Create())
            {
                context.Services.AddSingleton<IFindingQueries>(queries);
                context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(SampleHome.Now));
                context.Services.AddSingleton<ILogger<Findings>>(new FakeLogger<Findings>());
                context.Services.AddSingleton(new FindingsListAddress());
                context.Services.AddSingleton<IFindingTriage>(new FakeFindingTriage());
                context.AddBunitPersistentComponentState();
                FluentTestContext.UseInteractiveServer(context);

                context.Services.GetRequiredService<NavigationManager>().NavigateTo(HomeLinks.Findings(4, Severity.Critical, ScannerType.CodePattern));
                IRenderedComponent<Findings> page = context.Render<Findings>();

                page.WaitForAssertion(() =>
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(queries.LastFilter?.RepositoryId, Is.EqualTo(4));
                        Assert.That(queries.LastFilter?.Severities, Is.EqualTo(new[] { Severity.Critical }));
                        Assert.That(queries.LastFilter?.Types, Is.EqualTo(new[] { ScannerType.CodePattern }));
                        Assert.That(queries.LastFilter?.State, Is.EqualTo(FindingState.Open));
                    }
                });
            }
        }

        // Scan activity, opened at a Failed line's address, reads the repository Home meant
        [Test]
        public void Scans_IsReadBackByScanActivity()
        {
            FakeScanRunQueries queries = FakeScanRunQueries.Returning(SampleScanRuns.PageOf(1, SampleScanRuns.Run(1, 1, ScanRunStatus.Failed, SampleHome.Nightly, SampleHome.Nightly)));
            using (BunitContext context = FluentTestContext.Create())
            {
                context.Services.AddSingleton<IScanRunQueries>(queries);
                context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(SampleHome.Now));
                context.Services.AddSingleton<ILogger<ScanActivity>>(new FakeLogger<ScanActivity>());
                context.AddBunitPersistentComponentState();
                FluentTestContext.UseInteractiveServer(context);

                context.Services.GetRequiredService<NavigationManager>().NavigateTo(HomeLinks.Scans(1));
                IRenderedComponent<ScanActivity> page = context.Render<ScanActivity>();

                page.WaitForAssertion(() => Assert.That(queries.LastFilter?.RepositoryId, Is.EqualTo(1)));
            }
        }
    }
}
