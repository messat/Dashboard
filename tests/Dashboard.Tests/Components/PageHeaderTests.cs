using System.Linq;
using System.Net;
using Bunit;
using Dashboard.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The page pattern every page starts with: title, one-line subtitle, then a toolbar with filters left and the one
    // primary action right (Issue 2 design, decision 15)
    [TestFixture]
    public class PageHeaderTests
    {
        [Test]
        public void Render_ShowsTheTitleAsTheHeadingAndTheSubtitle()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<PageHeader> header = context.Render<PageHeader>(parameters => parameters
                    .Add(component => component.Title, "Repositories")
                    .Add(component => component.Subtitle, "Every repository the scanner has seen"));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(header.Find("h1").TextContent, Is.EqualTo("Repositories"));
                    Assert.That(header.Find(".subtitle").TextContent, Is.EqualTo("Every repository the scanner has seen"));
                }
            }
        }

        [Test]
        public void Render_WithoutFiltersOrAnAction_HasNoToolbar()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<PageHeader> header = context.Render<PageHeader>(parameters => parameters.Add(component => component.Title, "Home"));

                Assert.That(header.FindAll(".toolbar"), Is.Empty);
            }
        }

        [Test]
        public void Render_WithFiltersAndAnAction_PutsFiltersLeftAndTheActionRight()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<PageHeader> header = context.Render<PageHeader>(parameters => parameters
                    .Add(component => component.Title, "Findings")
                    .Add(component => component.Filters, "<input id=\"search\" />")
                    .Add(component => component.PrimaryAction, "<button id=\"action\">Scan now</button>"));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(header.Find(".toolbar .toolbar-filters #search"), Is.Not.Null);
                    Assert.That(header.Find(".toolbar .toolbar-action #action").TextContent, Is.EqualTo("Scan now"));
                }
            }
        }

        [Test]
        public void Render_SetsTheTabTitle()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<PageHeader> header = context.Render<PageHeader>(parameters => parameters.Add(component => component.Title, "Home"));

                RenderFragment? title = header.FindComponent<PageTitle>().Instance.ChildContent;
                string text = WebUtility.HtmlDecode(context.Render(title!).Markup);
                Assert.That(text, Is.EqualTo("Home · Code Repo Analysis"));
            }
        }
    }
}
