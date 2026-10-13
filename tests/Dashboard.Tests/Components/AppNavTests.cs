using System.Linq;
using AngleSharp.Dom;
using Bunit;
using Dashboard.Components.Layout;
using Microsoft.FluentUI.AspNetCore.Components;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The nav lists only pages that exist; each later Issue adds its own link with its page (Issue 2 design, decisions 2
    // and 13)
    [TestFixture]
    public class AppNavTests
    {
        [Test]
        public void Render_ListsOnlyHome()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<AppNav> nav = context.Render<AppNav>();

                IElement[] links = nav.FindAll("a").ToArray();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(links, Has.Length.EqualTo(1), nav.Markup);
                    Assert.That(links.FirstOrDefault()?.GetAttribute("href"), Is.EqualTo("/"));
                    Assert.That(links.FirstOrDefault()?.TextContent.Trim(), Is.EqualTo("Home"));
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
