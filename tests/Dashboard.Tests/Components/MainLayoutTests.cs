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

        // Fluent's header is 44 px, padded 8 px and on the accent, and its footer 36 px, padded and grey; the shell's own
        // header is 48 px and white and its footer 32 px, each drawing its own fill (Issue 2 design, decisions 12 and 14)
        [Test]
        public void Render_SizesTheHeaderAndFooterToTheShellsOwn()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                AddFooterServices(context);
                FluentTestContext.UseInteractiveServer(context);
                IRenderedComponent<MainLayout> layout = context.Render<MainLayout>(parameters => parameters.Add(component => component.Body, "<p>body text</p>"));

                string? layoutStyle = layout.Find(".fluent-layout").GetAttribute("style");
                string? headerStyle = layout.Find(".fluent-layout-item[area='header']").GetAttribute("style");
                string? footerStyle = layout.Find(".fluent-layout-item[area='footer']").GetAttribute("style");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(layoutStyle, Does.Contain("--layout-header-height: 48px"));
                    Assert.That(layoutStyle, Does.Contain("--layout-footer-height: 32px"));
                    Assert.That(headerStyle, Does.Contain("padding: 0").And.Contain("background: none"));
                    Assert.That(footerStyle, Does.Contain("padding: 0").And.Contain("background: none"));
                }
            }
        }

        // Shell.dc.html's nav is white with a 1 px divider on its right; Fluent's is grey like the page, with none
        [Test]
        public void Render_GivesTheNavAWhiteGroundAndADivider()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                AddFooterServices(context);
                FluentTestContext.UseInteractiveServer(context);
                IRenderedComponent<MainLayout> layout = context.Render<MainLayout>(parameters => parameters.Add(component => component.Body, "<p>body text</p>"));

                string? navStyle = layout.Find(".fluent-layout-item[area='nav']").GetAttribute("style");
                Assert.That(navStyle, Does.Contain("background: var(--colorNeutralBackground1)").And.Contain("border-right: 1px solid var(--colorNeutralStroke2)"));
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
