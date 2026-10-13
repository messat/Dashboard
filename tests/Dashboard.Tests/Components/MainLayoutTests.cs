using System.Threading.Tasks;
using AngleSharp.Dom;
using Bunit;
using Dashboard.Components.Layout;
using Dashboard.Configuration;
using Dashboard.Data;
using Dashboard.Tests.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.FluentUI.AspNetCore.Components;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    [TestFixture]
    public class MainLayoutTests
    {
        [Test]
        public void Render_ShowsTheHeaderTheNavAndThePage()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                AddFooterServices(context);
                FluentTestContext.UseInteractiveServer(context);
                IRenderedComponent<MainLayout> layout = context.Render<MainLayout>(parameters => parameters.Add(component => component.Body, "<p>body text</p>"));

                // The header links to / as well, so the nav's link is looked for inside the nav
                IElement homeLink = layout.FindComponent<FluentNav>().Find("a[href='/']");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(layout.FindComponent<AppHeader>(), Is.Not.Null);
                    Assert.That(layout.Markup, Does.Contain("Code Repo Analysis"));
                    Assert.That(layout.Markup, Does.Contain("body text"));
                    Assert.That(homeLink.TextContent.Trim(), Is.EqualTo("Home"));
                }
            }
        }

        // At 1024 px or narrower the nav moves into Fluent's drawer, opened by the header's hamburger (Issue 2 design,
        // decision 3; Issue 2 plan, Review Focus 5)
        [Test]
        public void Render_SwitchesToTheDrawerAt1024Pixels()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                AddFooterServices(context);
                FluentTestContext.UseInteractiveServer(context);
                IRenderedComponent<MainLayout> layout = context.Render<MainLayout>(parameters => parameters.Add(component => component.Body, "<p>body text</p>"));

                Assert.That(layout.FindComponent<FluentLayout>().Instance.MobileBreakdownWidth, Is.EqualTo(1024));
            }
        }

        // The layout renders the footer, which reads the repository count and names the queue (Issue 2 design, decision 14)
        private static void AddFooterServices(BunitContext context)
        {
            context.Services.AddSingleton<IRepositoryQueries>(new FakeRepositoryQueries(() => Task.FromResult(7)));
            context.Services.AddSingleton(Options.Create(new QueueOptions { Name = "scan-ondemand", ConnectionString = "UseDevelopmentStorage=true" }));
            context.Services.AddSingleton<ILogger<StatusFooter>>(NullLogger<StatusFooter>.Instance);
            context.AddBunitPersistentComponentState();
        }
    }
}
