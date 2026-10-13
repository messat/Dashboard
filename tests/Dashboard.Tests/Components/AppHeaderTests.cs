using System.Linq;
using AngleSharp.Dom;
using Bunit;
using Dashboard.Components.Layout;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The header from Shell.dc.html: the shield and the name, the centred logo and the empty user slot (Issue 2 design,
    // decision 12)
    [TestFixture]
    public class AppHeaderTests
    {
        [Test]
        public void Render_LinksTheShieldAndTheNameHome()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<AppHeader> header = context.Render<AppHeader>();

                IElement? nameLink = header.FindAll("a[href='/']").SingleOrDefault(link => link.TextContent.Trim() == "Code Repo Analysis");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(nameLink, Is.Not.Null, header.Markup);
                    Assert.That(nameLink?.QuerySelector("svg"), Is.Not.Null, "the shield icon is inside the link");
                }
            }
        }

        [Test]
        public void Render_ShowsTheLogoAsALinkHome()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<AppHeader> header = context.Render<AppHeader>();

                IElement logo = header.Find("img[src='images/blacklight-logo.png']");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(logo.GetAttribute("alt"), Is.EqualTo("Blacklight Software"));
                    Assert.That(logo.Closest("a")?.GetAttribute("href"), Is.EqualTo("/"));
                }
            }
        }

        // Easy Auth's avatar will go here (#97); until then it holds nothing and is not announced
        [Test]
        public void Render_KeepsAnEmptyUserSlotHiddenFromScreenReaders()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<AppHeader> header = context.Render<AppHeader>();

                IElement slot = header.Find(".user-slot");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(slot.GetAttribute("aria-hidden"), Is.EqualTo("true"));
                    Assert.That(slot.ChildElementCount, Is.Zero);
                    Assert.That(slot.TextContent.Trim(), Is.Empty);
                }
            }
        }

        // Fluent draws its hamburger white, for its own accent header, which vanishes on this white one; Shell.dc.html's is
        // the neutral icon colour
        [Test]
        public void Render_DrawsTheHamburgerInTheNeutralIconColour()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<AppHeader> header = context.Render<AppHeader>();

                IElement icon = header.Find(".fluent-layout-hamburger svg");
                Assert.That(icon.GetAttribute("style"), Does.Contain("fill: var(--colorNeutralForeground2)"));
            }
        }

        // Blazor focuses the first h1 after navigation, which must be the page's own (Issue 2 plan, Review Focus 1)
        [Test]
        public void Render_HasNoHeading()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<AppHeader> header = context.Render<AppHeader>();

                Assert.That(header.FindAll("h1, h2, h3, h4, h5, h6"), Is.Empty);
            }
        }
    }
}
