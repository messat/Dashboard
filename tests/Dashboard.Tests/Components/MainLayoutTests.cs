using AngleSharp.Dom;
using Bunit;
using Dashboard.Components.Layout;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    [TestFixture]
    public class MainLayoutTests
    {
        [Test]
        public void Render_ShowsTheHeaderAndTheHomeLink()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<MainLayout> layout = context.Render<MainLayout>(parameters => parameters.Add(component => component.Body, "<p>body text</p>"));

                IElement homeLink = layout.Find("a[href='/']");
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(layout.Markup, Does.Contain("Code Repo Analysis"));
                    Assert.That(layout.Markup, Does.Contain("body text"));
                    Assert.That(homeLink.TextContent.Trim(), Is.EqualTo("Home"));
                }
            }
        }
    }
}
