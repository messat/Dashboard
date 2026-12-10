using Bunit;
using Dashboard.Components.Overview;
using NUnit.Framework;
using Icons = Microsoft.FluentUI.AspNetCore.Components.Icons;

namespace Dashboard.Tests.Components
{
    // A Fluent icon drawn as its own SVG, for icons inside Home's links: FluentIcon binds click and key handlers, which a
    // link must not have inside it (Issue 6 plan, Review Focus 5)
    [TestFixture]
    public class PlainIconTests
    {
        [Test]
        public void Render_DrawsTheIconsSvg_Hidden_WithNoHandlers()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                Icons.Regular.Size16.Key key = new Icons.Regular.Size16.Key();

                IRenderedComponent<PlainIcon> icon = context.Render<PlainIcon>(parameters => parameters.Add(component => component.Value, key));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(icon.Find("svg").GetAttribute("viewBox"), Is.EqualTo("0 0 16 16"));
                    Assert.That(icon.Find("svg").GetAttribute("aria-hidden"), Is.EqualTo("true"));
                    Assert.That(icon.Find("svg").InnerHtml, Does.Contain("<path"));
                    Assert.That(icon.Markup, Does.Not.Contain("blazor:on"));
                }
            }
        }
    }
}
