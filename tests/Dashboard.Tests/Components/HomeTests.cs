using System.Threading.Tasks;
using Bunit;
using Dashboard.Components.Pages;
using Dashboard.Data;
using Dashboard.Tests.Data;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace Dashboard.Tests.Components
{
    // The home page until Issue 6: a placeholder in the page pattern, reading nothing (Issue 2 design, decisions 14 to 16)
    [TestFixture]
    public class HomeTests
    {
        // The page pattern with the brief's first job for Home, and a card saying what will show there (decision 16)
        [Test]
        public void Render_ShowsTheHeaderAndThePlaceholder()
        {
            using (BunitContext context = FluentTestContext.Create())
            {
                IRenderedComponent<Home> home = context.Render<Home>();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(home.Find("h1").TextContent, Is.EqualTo("Home"));
                    Assert.That(home.Find(".subtitle").TextContent, Is.EqualTo("How healthy your repositories are right now"));
                    Assert.That(home.Markup, Does.Contain("Open findings by severity, type and repository will show here."));
                }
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
