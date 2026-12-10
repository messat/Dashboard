using System.Linq;
using AngleSharp.Dom;
using Bunit;
using Dashboard.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The nav lists only pages that exist; each later Issue adds its own link with its page (Issue 2 design, decisions 2
    // and 13)
    [TestFixture]
    public class AppNavTests
    {
        // Repositories after Home, then Findings, then Scan activity, as Shell.dc.html orders them (Issue 5 design, decision
        // 49; Issue 3 design, decision 28; Issue 4 design, decision 21)
        [Test]
        public void Render_ListsHomeRepositoriesFindingsThenScanActivity()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<AppNav> nav = context.Render<AppNav>();

                IElement[] links = nav.FindAll("a").ToArray();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(links.Select(link => link.GetAttribute("href")), Is.EqualTo(new[] { "/", "/repositories", "/findings", "/scans" }), nav.Markup);
                    Assert.That(links.Select(link => link.TextContent.Trim()), Is.EqualTo(new[] { "Home", "Repositories", "Findings", "Scan activity" }));
                }
            }
        }

        [Test]
        public void Render_OnTheHomePage_MarksHomeActive()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                // bUnit's navigation starts at the site root, the home page
                IRenderedComponent<AppNav> nav = context.Render<AppNav>();

                Assert.That(nav.FindComponent<FluentNavItem>().Instance.Active, Is.True);
            }
        }

        [Test]
        public void Render_OnTheRepositoriesPage_MarksRepositoriesActive()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                context.Services.GetRequiredService<NavigationManager>().NavigateTo("/repositories");

                IRenderedComponent<AppNav> nav = context.Render<AppNav>();

                FluentNavItem[] items = nav.FindComponents<FluentNavItem>().Select(item => item.Instance).ToArray();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(items.Select(item => item.Active), Is.EqualTo(new[] { false, true, false, false }));
                    Assert.That(nav.Find("[aria-current='page']").TextContent.Trim(), Is.EqualTo("Repositories"));
                }
            }
        }

        // Selected on the list, filtered too as a shared link or a repository's row opens it, and on every finding's own page,
        // which is why the item matches by prefix (Issue 5 design, decision 49)
        [TestCase("/findings")]
        [TestCase("/findings?repo=3&severity=Critical&status=All")]
        [TestCase("/findings/42")]
        public void Render_OnTheFindingsPages_MarksFindingsActive(string address)
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                context.Services.GetRequiredService<NavigationManager>().NavigateTo(address);

                IRenderedComponent<AppNav> nav = context.Render<AppNav>();

                FluentNavItem[] items = nav.FindComponents<FluentNavItem>().Select(item => item.Instance).ToArray();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(items.Select(item => item.Active), Is.EqualTo(new[] { false, false, true, false }));
                    Assert.That(nav.Find("[aria-current='page']").TextContent.Trim(), Is.EqualTo("Findings"));
                }
            }
        }

        // Filtered too, as a shared link or Home's Needs attention opens it (Issue 4 design, decisions 11 and 21)
        [Test]
        public void Render_OnTheScansPage_MarksScanActivityActive()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                context.Services.GetRequiredService<NavigationManager>().NavigateTo("/scans?repo=3&status=Failed");

                IRenderedComponent<AppNav> nav = context.Render<AppNav>();

                FluentNavItem[] items = nav.FindComponents<FluentNavItem>().Select(item => item.Instance).ToArray();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(items.Select(item => item.Active), Is.EqualTo(new[] { false, false, false, true }));
                    Assert.That(nav.Find("[aria-current='page']").TextContent.Trim(), Is.EqualTo("Scan activity"));
                }
            }
        }

        // Fluent's nav paints its own grey; the shell's nav sits on the white the layout gives it (decision 13)
        [Test]
        public void Render_LeavesTheGroundToTheLayout()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<AppNav> nav = context.Render<AppNav>();

                Assert.That(nav.Find("nav").GetAttribute("style"), Does.Contain("background: none"));
            }
        }
    }
}
