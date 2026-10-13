using System.Threading.Tasks;
using Bunit;
using Dashboard.Components.Pages;
using Dashboard.Data;
using Dashboard.Tests.Data;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The home page until Issue 6: its count moved to the footer, so it reads nothing (Issue 2 design, decisions 14 and 16)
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

        [Test]
        public void Render_ReadsNothing()
        {
            FakeRepositoryQueries queries = new FakeRepositoryQueries(() => Task.FromResult(7));
            using (BunitContext context = FluentTestContext.Create())
            {
                context.Services.AddSingleton<IRepositoryQueries>(queries);

                context.Render<Home>();

                Assert.That(queries.Calls, Is.Zero);
            }
        }
    }
}
