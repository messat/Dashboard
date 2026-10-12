using Bunit;
using Dashboard.Components.Pages;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    [TestFixture]
    public class HomeTests
    {
        [Test]
        public void Render_ShowsTheHeading()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<Home> home = context.Render<Home>();

                Assert.That(home.Find("h1").TextContent, Is.EqualTo("Home"));
            }
        }
    }
}
